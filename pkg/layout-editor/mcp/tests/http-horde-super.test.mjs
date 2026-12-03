import assert from "node:assert/strict";
import { readFileSync, mkdtempSync, writeFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { execFileSync } from "node:child_process";
import { createRequire } from "node:module";
import { test } from "node:test";
import { modeToolDefinitions } from "../dist/level-mode.js";

const root = new URL("../../../", import.meta.url);
const editor = new URL("Assets/Editor/LayoutEditor/", root);
function block(source, marker) {
  const start = source.indexOf(marker);
  assert.notEqual(start, -1, marker);
  const tokens = /@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\/\/[^\n]*|\/\*[\s\S]*?\*\/|[{}]/g;
  tokens.lastIndex = source.indexOf("{", start);
  let depth = 0;
  for (let match; (match = tokens.exec(source));) {
    if (match[0] === "{") depth++;
    if (match[0] === "}" && --depth === 0) return source.slice(start, tokens.lastIndex);
  }
  throw new Error(marker);
}

test("production HTTP Horde RPC, raw validator, clone, readback and schema in C#4", { timeout: 120000 }, () => {
  const http = readFileSync(new URL("LayoutEditorHttpServer.cs", editor), "utf8");
  const models = readFileSync(new URL("LayoutEditorModels.cs", editor), "utf8");
  const store = readFileSync(new URL("LayoutEditorLevelModeStore.cs", editor), "utf8");
  const bake = readFileSync(new URL("LayoutEditorHordeSuperBake.cs", editor), "utf8");
  const smart = readFileSync(new URL("LayoutEditorHordeSmartConfig.cs", editor), "utf8");
  const methods = ["private static string HandleMcpRpc(", "private sealed class McpModeToolException", "private static string McpModeErrorResult(", "private static void RequireMcpModePath(", "private static LevelModeConfigDto ReadMcpModeConfig(", "private static string WritableMcpModeJson(", "private static string HandleMcpModeTool(", "private static Dictionary<string, string> McpObjectProperties(", "private static HordeSmartPreviewRequestDto ParseHordeSmartPreview(", "private static void ValidateMcpModeJson(", "private static void ValidateMcpModeNumber(", "private static string McpResult(", "private static string McpError(", "private static string JsonString(", "private static string EscapeJson(", "private static string ExtractJsonProperty("].map(m => block(http, m)).join("\n");
  const dtos = ["LevelModeRecipePhaseDto", "HordeWaveDto", "HordeDoorQueueDto", "HordeSuperConfigDto", "HordeSuperDoorRuleDto", "HordeSmartConfigDto", "HordeSmartPlayerDto", "HordeSmartWaveOverrideDto", "HordePlayerConfigDto", "LevelModeChangeDto", "LevelModeConfigDto"].map(n => block(models, `public class ${n}\n`)).join("\n")
    + "\n" + ["HordeSmartPreviewRequestDto", "HordeSmartPreviewResponseDto", "HordeSmartPreviewEnvelopeDto", "HordeSmartWaveStatsDto"].map(n => block(smart, `public class ${n}\n`)).join("\n");
  const storeMethods = ["public static LevelModeConfigDto ParseJson(", "public static LevelModeConfigDto ParseAuthoringJson(", "private static LevelModeConfigDto ParseUncompiledJson(", "public static string ToJson(", "public static string ToAuthoringJson(", "internal static bool IsEmptySmartConfigJson(", "private static bool FindSuperJsonValue(", "private static bool FindJsonValue(", "public static bool HasDoorQueues(", "public static string CompileDoorQueues(", "public static string ValidateDoorQueues(", "private static string ExpandDoorQueues(", "internal static string GetQueueEnemyGuids(", "public static string ValidateHordeWaveOpeners("].map(m => block(store, m)).join("\n");
  const bakeMethods = ["public static string ValidateConfig(", "public static int ReplacementCount(", "private static bool Finite(", "public static bool ValidDoorPath(", "private static bool HasPeriodicWaves("].map(m => block(bake, m)).join("\n");
  const harness = String.raw`using System; using System.IO; using System.Text; using System.Collections.Generic;
public static class JsonUtility {
 static System.Text.Json.JsonSerializerOptions Options=new System.Text.Json.JsonSerializerOptions{IncludeFields=true};
 public static bool Materialize=true,MaterializeInPlace;
 public static T FromJson<T>(string json){var value=System.Text.Json.JsonSerializer.Deserialize<T>(json,Options);if(Materialize){var mode=value as LevelModeConfigDto;if(mode!=null){if(mode.hordeSuper==null)mode.hordeSuper=new HordeSuperConfigDto();if(mode.hordeSmartConfig==null)mode.hordeSmartConfig=new HordeSmartConfigDto();}var args=value as McpArgumentsDto;if(args!=null&&args.config!=null){if(args.config.hordeSuper==null)args.config.hordeSuper=new HordeSuperConfigDto();if(args.config.hordeSmartConfig==null)args.config.hordeSmartConfig=new HordeSmartConfigDto();}}return value;}
 public static string ToJson<T>(T value,bool pretty=false){var mode=value as LevelModeConfigDto;if(MaterializeInPlace&&mode!=null){if(mode.hordeSuper==null)mode.hordeSuper=new HordeSuperConfigDto();if(mode.hordeSmartConfig==null)mode.hordeSmartConfig=new HordeSmartConfigDto{players=new HordeSmartPlayerDto[0]};}var json=System.Text.Json.JsonSerializer.Serialize(value,Options);return Materialize?json.Replace("\"hordeSuper\":null","\"hordeSuper\":{}").Replace("\"hordeSmartConfig\":null","\"hordeSmartConfig\":{}"):json;}
}
public static class LayoutEditorJson{public static string ToJson<T>(T v){var mode=v as LevelModeConfigDto;if(mode!=null)return LayoutEditorLevelModeStore.ToJson(mode);var preview=v as HordeSmartPreviewResponseDto;if(preview!=null)return LayoutEditorHordeSmartConfig.ToPreviewJson(preview);return JsonUtility.ToJson(v);}}
public static class AssetDatabase{public static string AssetPathToGUID(string path){return path.EndsWith("/horde_puddin_c.asset")?"46ad22c225801e14c8ca372c9671ef19":path.EndsWith("/unbread_a.asset")?"c9d50a79716f8c84f990d6c36c8ca5cf":"665f525a4078ed6419ad063d67556adc";}}
public class IngredientEntryDto{public string guid;}
__DTOS__
public class McpArgumentsDto{public LevelModeConfigDto config;public string assetPath,gameMode,setName,levelId,levelName,levelNameZH;public bool confirm,convertHordeObjects;}
public class McpRpcParamsDto{public string name;public McpArgumentsDto arguments;}
public class McpRpcRequestDto{public string method;public McpRpcParamsDto @params;}
public class LevelCreateDto{public string setName,levelId,levelName,levelNameZH,gameMode;}
public class LevelSummaryDto{public string sceneName,assetPath;}
public class LevelListDto{public LevelSummaryDto[] levels;}
public class LevelDetailDto{public string levelInfoAssetPath,gameMode;}
public static class LayoutEditorWriteBackHistory{public static void BeginForInfo(string a,string b){}public static void CommitNow(){}public static void Abort(){}}
public static class LayoutEditorLevelModeStore{
  public const int MaxJsonBytes=2097152,MaxRecipesPerMenu=256,MaxEnemiesPerWave=256,MaxWavesPerPlayer=128,MaxSeconds=86400;
  public const string HordeEnemyCatalogRoot="Assets/common04/game_environment/horde/enemies";
  private static object ResolveEnemy(string guid){return new object();}
 __STORE__
  public static string Validate(LevelModeConfigDto m,bool authoringRead=false){return LayoutEditorHordeSuperBake.ValidateConfig(m);}
}
public static class LayoutEditorHordeSuperBake{__BAKE__}
// Preview dispatch/validation is production; generation is independently covered
// by the production generator's dedicated harness, not duplicated in this RPC test.
public static class LayoutEditorHordeSmartConfig{
 public static int Previews;public static HordeSmartPreviewRequestDto Last;
 __PREVIEW_JSON__
 public static HordeSmartPreviewResponseDto Preview(HordeSmartPreviewRequestDto request){Previews++;Last=request;return new HordeSmartPreviewResponseDto{config=request.config,sourceHash=new string('a',64),warnings=new string[0],stats=new HordeSmartWaveStatsDto[0]};}
}
public static class LayoutEditorLevelAdminApi{
 public static LevelModeConfigDto Saved;public static int Writes;public static string Corrupt;
  public static LevelModeConfigDto GetLevelModeConfig(string p){var m=LayoutEditorLevelModeStore.ParseAuthoringJson(LayoutEditorLevelModeStore.ToJson(Saved));if(Corrupt=="float")m.hordeSuper.scale*=1.0000001f;if(Corrupt=="scale")m.hordeSuper.scale+=1;if(Corrupt=="null")m.hordeSuper=null;if(Corrupt=="enabled")m.hordeSuper=new HordeSuperConfigDto();if(Corrupt=="rule")m.hordeConfigs[0].superDoorRules[0].count++;if(Corrupt=="wave")m.hordeConfigs[0].waves[0].superEnemyCount=-1;if(Corrupt=="queue")m.hordeConfigs[3].waves[0].doorQueues[0].doorPath="Other/Door";if(Corrupt=="array")m.hordeConfigs[3].waves[0].enemyGuids[0]=new string('b',32);if(Corrupt=="legacy-apples")for(int i=0;i<m.hordeConfigs[3].waves[0].enemyGuids.Length;i++)m.hordeConfigs[3].waves[0].enemyGuids[i]="665f525a4078ed6419ad063d67556adc";if(Corrupt=="time")m.hordeConfigs[3].waves[0].spawnTimes[0]++;if(Corrupt=="drop")m.hordeConfigs[3].waves[0].doorQueues=null;if(Corrupt=="smart-drop")m.hordeSmartConfig=null;if(Corrupt=="smart-difficulty")m.hordeSmartConfig.players[2].difficulty++;if(Corrupt=="intro")m.hordeConfigs[3].waves[0].spawnAfterIntro=false;return m;}
 public static string UpdateLevelModeConfig(string p,LevelModeConfigDto m){Writes++;Saved=LayoutEditorLevelModeStore.ParseJson(LayoutEditorLevelModeStore.ToJson(m));Array.Reverse(Saved.hordeConfigs[0].superDoorRules);return null;}
 public static string CreateLevel(LevelCreateDto d){return null;}public static string ChangeLevelMode(LevelModeChangeDto d){return null;}
 public static LevelListDto ScanLevels(string s){return new LevelListDto();}public static LevelDetailDto GetLevel(string p){return new LevelDetailDto{levelInfoAssetPath=p,gameMode=Saved.gameMode};}
}
public class Rpc{
 __METHODS__
 private static string HandleMcpTool(string n,McpArgumentsDto a){return HandleMcpModeTool(n,a);}
 private static string HandleMcpSettingsTool(string n,string a){throw new Exception("unexpected settings");}
 public static string Call(string json){return HandleMcpRpc(json);}
 public static void Validate(string json){ValidateMcpModeJson(json,typeof(LevelModeConfigDto));}
  public static string Writable(LevelModeConfigDto m){return WritableMcpModeJson(m);}
  public static string Direct(LevelModeConfigDto m){return HandleMcpModeTool("oc2_save_level_mode_config",new McpArgumentsDto{config=m,confirm=true});}
  public static string Read(){return HandleMcpModeTool("oc2_get_level_mode_config",new McpArgumentsDto{assetPath="Assets/LevelSets/test/data/one/info.asset"});}
}
public static class Checks{
 static int count;const string Path="Assets/LevelSets/test/data/one/info.asset";
 static void Check(bool v,string m){count++;if(!v)throw new Exception(m);}
 static LevelModeConfigDto Mode(){var m=new LevelModeConfigDto{assetPath=Path,gameMode="Horde",targetHealth=100,kitchenHealth=200,minOrderCount=1,maxOrderCount=3,hordeSuper=new HordeSuperConfigDto(),hordeConfigs=new HordePlayerConfigDto[4]};for(int p=0;p<4;p++)m.hordeConfigs[p]=new HordePlayerConfigDto{targetRepairCostMax=20,superDoorRules=new[]{new HordeSuperDoorRuleDto{doorPath="Root/Z",firstWave=1,everyNWaves=2,count=1},new HordeSuperDoorRuleDto{doorPath="Root/A",firstWave=1,everyNWaves=2,count=1}},waves=new[]{new HordeWaveDto{id="w1",intervalSeconds=1,recipeGuids=new[]{new string('a',32)},enemyGuids=new[]{new string('b',32),new string('b',32)},spawnTimes=new[]{0,0}}}};return m;}
  static string Call(string config){return Rpc.Call("{\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"oc2_save_level_mode_config\",\"arguments\":{\"confirm\":true,\"config\":"+config+"}}}");}
  static string HttpCall(string config){
   var reservation=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);reservation.Start();var port=((System.Net.IPEndPoint)reservation.LocalEndpoint).Port;reservation.Stop();
   var url="http://127.0.0.1:"+port+"/";var listener=new System.Net.HttpListener();listener.Prefixes.Add(url);listener.Start();Exception failure=null;
   var thread=new System.Threading.Thread(delegate(){try{var context=listener.GetContext();var request=new StreamReader(context.Request.InputStream).ReadToEnd();var response=Rpc.Call(request);var bytes=Encoding.UTF8.GetBytes(response);context.Response.ContentType="application/json";context.Response.ContentLength64=bytes.Length;context.Response.OutputStream.Write(bytes,0,bytes.Length);context.Response.Close();}catch(Exception ex){failure=ex;}});thread.IsBackground=true;thread.Start();
   try{using(var client=new System.Net.Http.HttpClient()){client.Timeout=TimeSpan.FromSeconds(10);var body="{\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"oc2_save_level_mode_config\",\"arguments\":{\"confirm\":true,\"config\":"+config+"}}}";var result=client.PostAsync(url+"api/mcp",new System.Net.Http.StringContent(body,Encoding.UTF8,"application/json")).GetAwaiter().GetResult().Content.ReadAsStringAsync().GetAwaiter().GetResult();if(!thread.Join(10000))throw new Exception("HTTP fixture timeout");if(failure!=null)throw failure;return result;}}finally{listener.Close();}
  }
 static string Json(LevelModeConfigDto m){return LayoutEditorLevelModeStore.ToJson(m);}
  static void Invalid(string json){var before=LayoutEditorLevelAdminApi.Writes;try{Rpc.Validate(json);throw new Exception("accepted "+json);}catch(ArgumentException){}catch(InvalidDataException){}Check(Call(json).Contains("INVALID_ARGUMENT"),"RPC reject");Check(before==LayoutEditorLevelAdminApi.Writes,"no writes");}
  static void InvalidCall(string json){var before=LayoutEditorLevelAdminApi.Writes;Check(Call(json).Contains("INVALID_ARGUMENT"),"queue RPC reject "+json);Check(before==LayoutEditorLevelAdminApi.Writes,"queue no writes");}
  static LevelModeConfigDto Queues(){var m=Mode();foreach(var p in m.hordeConfigs){p.waves[0].enemyGuids=new string[0];p.waves[0].spawnTimes=new int[0];p.waves[0].doorQueues=new[]{new HordeDoorQueueDto{doorPath="Root/Z",normalCount=1,level2Count=1,superCount=1,intervalSeconds=3,startTimeSeconds=10},new HordeDoorQueueDto{doorPath="Root/A",normalCount=1,intervalSeconds=2,startTimeSeconds=100}};}return m;}
 static HordeSmartConfigDto Smart(){var s=new HordeSmartConfigDto{waveCount=3,players=new HordeSmartPlayerDto[4]};for(int p=0;p<4;p++)s.players[p]=new HordeSmartPlayerDto{difficulty=new[]{70,80,90,100}[p],waves=new[]{new HordeSmartWaveOverrideDto{waveId="w1",difficultyOffset=-5,authoringHash=new string('a',64),sourceHash=new string('b',64)}}};return s;}
 static string Preview(string arguments){return Rpc.Call("{\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"oc2_preview_horde_smart_config\",\"arguments\":"+arguments+"}}");}
 static void SmartChecks(){
  var m=Queues();m.hordeSmartConfig=Smart();foreach(var p in m.hordeConfigs)p.waves[0].spawnAfterIntro=true;
  var json=Json(m);var before=LayoutEditorLevelAdminApi.Writes;
  Check(Call(json).Contains("\"verified\":true")&&LayoutEditorLevelAdminApi.Writes==before+1,"smart authoring and time mode save together exactly once");
  Check(LayoutEditorLevelAdminApi.Saved.hordeSmartConfig.players[2].difficulty==90&&LayoutEditorLevelAdminApi.Saved.hordeSmartConfig.players[0].waves[0].difficultyOffset==-5,"smart player and wave parameters survive normalization");
  Check(Rpc.Read().Contains(new string('a',64))&&Rpc.Read().Contains("\"spawnAfterIntro\":true"),"GET retains provenance and explicit timing opt-in");
  foreach(var corruption in new[]{"smart-drop","smart-difficulty","intro"}){LayoutEditorLevelAdminApi.Corrupt=corruption;before=LayoutEditorLevelAdminApi.Writes;Check(Call(json).Contains("READBACK_FAILED"),"smart readback detects "+corruption);Check(LayoutEditorLevelAdminApi.Writes==before+1,"smart failed readback never retries");}
  LayoutEditorLevelAdminApi.Corrupt=null;
  foreach(var raw in new[]{"null","0","1","\"true\"","[]","{}"})Invalid(json.Replace("\"spawnAfterIntro\":true","\"spawnAfterIntro\":"+raw));
  foreach(var raw in new[]{"null","0","\"false\"","[]","{}"})Invalid(json.Replace("\"overrideTiming\":false","\"overrideTiming\":"+raw));
  Invalid(json.Replace("\"difficultyOffset\":-5","\"difficultyOffset\":\"-5\""));
  Invalid(json.Replace("\"difficulty\":70","\"difficulty\":false"));
  Invalid(json.Replace("\"hordeSmartConfig\":"+JsonUtility.ToJson(m.hordeSmartConfig),"\"hordeSmartConfig\":[]"));
  var absent=Mode();var legacy=Json(absent).Replace("\"hordeSmartConfig\":null,","").Replace("\"spawnAfterIntro\":false,","");
  Check(Call(legacy).Contains("\"verified\":true")&&LayoutEditorLevelAdminApi.Saved.hordeSmartConfig==null&&!LayoutEditorLevelAdminApi.Saved.hordeConfigs[0].waves[0].spawnAfterIntro,"missing metadata/timing retain legacy opt-out even when inline serializer materializes references");
  var random=Mode();random.hordeConfigs[0].waves[0].spawnAfterIntro=true;InvalidCall(Json(random));
  var settings=JsonUtility.ToJson(Smart());
  var args="{\"config\":"+legacy+",\"settings\":"+settings+",\"scope\":\"wave\",\"playerIndex\":2,\"waveId\":\"w1\"}";
  before=LayoutEditorLevelAdminApi.Writes;var calls=LayoutEditorHordeSmartConfig.Previews;
  Check(Preview(args).Contains("\"generatorVersion\":1")&&LayoutEditorHordeSmartConfig.Previews==calls+1,"new read-only RPC branch dispatches to shared preview generator");
  Check(LayoutEditorLevelAdminApi.Writes==before&&LayoutEditorHordeSmartConfig.Last.playerIndex==2&&LayoutEditorHordeSmartConfig.Last.waveId=="w1"&&LayoutEditorHordeSmartConfig.Last.config.hordeSmartConfig==null,"preview preserves exact scope, normalizes nested legacy opt-in and makes no writes");
  Check(Preview(args).Contains("\"generatorVersion\":1")&&LayoutEditorLevelAdminApi.Writes==before,"read-only preview may be safely repeated");
  var unselected=Queues();unselected.hordeSmartConfig=Smart();unselected.hordeConfigs[0].waves[0].enemyGuids=new[]{new string('c',32)};unselected.hordeConfigs[0].waves[0].spawnTimes=new[]{77};unselected.hordeConfigs[1].waves[0].doorQueues=new HordeDoorQueueDto[0];
  var authoringArgs="{\"config\":"+JsonUtility.ToJson(unselected)+",\"settings\":"+settings+",\"scope\":\"wave\",\"playerIndex\":2,\"waveId\":\"w1\"}";
  Check(Preview(authoringArgs).Contains("\"generatorVersion\":1")&&LayoutEditorLevelAdminApi.Writes==before,"preview accepts uncompiled authoring input without invoking save");
  var untouched=LayoutEditorHordeSmartConfig.Last.config;
  Check(untouched.hordeConfigs[0].waves[0].doorQueues[0].doorPath=="Root/Z"&&untouched.hordeConfigs[0].waves[0].enemyGuids.Length==1&&untouched.hordeConfigs[0].waves[0].spawnTimes[0]==77,"actual RPC authoring parser preserves unrelated door ordering and stale derived arrays");
  Check(untouched.hordeConfigs[1].waves[0].doorQueues!=null&&untouched.hordeConfigs[1].waves[0].doorQueues.Length==0,"actual RPC authoring parser preserves unrelated explicit empty queue array");
  foreach(var bad in new[]{args.Replace("\"playerIndex\":2,",""),args.Replace("\"playerIndex\":2","\"playerIndex\":\"2\""),args.Replace("\"waveId\":\"w1\"","\"waveId\":null"),args.Replace("\"scope\":\"wave\"","\"scope\":true"),args.Replace("\"scope\":\"wave\"","\"scope\":\"invalid\""),args.Replace("\"settings\":"+settings+",",""),args.Replace("\"difficulty\":70","\"difficulty\":false")}){calls=LayoutEditorHordeSmartConfig.Previews;Check(Preview(bad).Contains("INVALID_ARGUMENT")&&LayoutEditorHordeSmartConfig.Previews==calls&&LayoutEditorLevelAdminApi.Writes==before,"preview invalid raw request rejected without generation or writes");}
 }
 static void InPlaceRpcChecks(){
  var legacy=Mode();legacy.hordeSuper=null;foreach(var player in legacy.hordeConfigs)player.superDoorRules=null;
  JsonUtility.MaterializeInPlace=true;
  var before=LayoutEditorLevelAdminApi.Writes;var json=Json(legacy);
  Check(legacy.hordeSmartConfig==null&&legacy.hordeSuper==null&&json.Contains("\"hordeSmartConfig\":null"),"RPC mode serialization restores original null references after Unity mutates input");
  Check(Call(json).Contains("\"verified\":true")&&LayoutEditorLevelAdminApi.Writes==before+1,"legacy save and readback still succeed with actual in-place serializer mutation");
  Check(LayoutEditorLevelAdminApi.Saved.hordeSmartConfig==null&&LayoutEditorLevelAdminApi.Saved.hordeSuper==null,"legacy persistence does not gain an empty default profile or super opt-in");
  Check(Rpc.Read().Contains("\"hordeSmartConfig\":null")&&Rpc.Read().Contains("\"hordeSuper\":null"),"GET emits true null opt-outs instead of a generated default shell");
  Check(LayoutEditorLevelAdminApi.Saved.hordeSmartConfig==null&&LayoutEditorLevelAdminApi.Saved.hordeSuper==null,"GET serialization leaves loaded legacy source unchanged");
  before=LayoutEditorLevelAdminApi.Writes;
  var inspected=Preview("{\"config\":"+json+",\"settings\":"+JsonUtility.ToJson(Smart())+",\"scope\":\"inspect\"}");
  Check(inspected.Contains("\"hordeSmartConfig\":null")&&inspected.Contains("\"hordeSuper\":null")&&LayoutEditorLevelAdminApi.Writes==before,"actual preview response serializer keeps nested legacy opt-outs null without saving");
  Check(LayoutEditorHordeSmartConfig.Last.config.hordeSmartConfig==null&&LayoutEditorHordeSmartConfig.Last.config.hordeSuper==null,"preview envelope serialization does not materialize optional objects into returned candidate");
  var full=Queues();full.hordeSmartConfig=Smart();var profile=full.hordeSmartConfig;var records=profile.players[0].waves;
  Check(Call(Json(full)).Contains("\"verified\":true"),"complete authoring profile survives HTTP persistence with in-place serializer enabled");
  Check(ReferenceEquals(full.hordeSmartConfig,profile)&&ReferenceEquals(profile.players[0].waves,records)&&LayoutEditorLevelAdminApi.Saved.hordeSmartConfig.players[0].waves[0].authoringHash==new string('a',64),"RPC preserves full profile identity, wave records and fingerprints");
  JsonUtility.MaterializeInPlace=false;
 }
 public static void Main(){
  var m=Mode();var json=Json(m);Check(Call(json).Contains("\"verified\":true"),"save super");Check(m.hordeConfigs[0].superDoorRules[0].doorPath=="Root/Z","clone does not mutate");Check(Rpc.Writable(m).IndexOf("Root/A")<Rpc.Writable(m).IndexOf("Root/Z"),"ordinal rules");
  foreach(var raw in new[]{"null","{}","[]","true","\"2\"","1.5","-2","257","01","+1"})Invalid(json.Replace("\"superEnemyCount\":0","\"superEnemyCount\":"+raw));
  foreach(var raw in new[]{"[]","false","\"x\"","0"})Invalid(json.Replace("\"hordeSuper\":"+JsonUtility.ToJson(m.hordeSuper),"\"hordeSuper\":"+raw));
  foreach(var raw in new[]{"null","\"2\"","true","[]","{}"})Invalid(json.Replace("\"scale\":2","\"scale\":"+raw));
  Invalid(json.Replace("\"scale\":2,",""));Invalid(json.Replace("\"scale\":2","\"scale\":2,\"unknown\":0"));Invalid(json.Replace("\"doorPath\":\"Root/Z\"","\"doorPath\":2"));Invalid(json.Replace("\"firstWave\":1","\"firstWave\":\"1\""));Invalid(json.Replace("\"count\":1","\"count\":1,\"unknown\":0"));Invalid(json.Replace("\"superEnemyCount\":0","\"superEnemyCount\":0,\"unknown\":0"));
  Invalid(json.Replace("\"targetRepairCostMax\":20","\"targetRepairCostMax\":20,\"unknown\":0"));Invalid(json.Replace("\"kitchenHealth\":200","\"kitchenHealth\":200,\"unknown\":0"));
  foreach(var field in new[]{"targetHealth","repairCost","recipeCount","scale","targetDamage","kitchenDamage"}){var properties=System.Text.Json.JsonDocument.Parse(JsonUtility.ToJson(m.hordeSuper)).RootElement;var raw=properties.GetProperty(field).GetRawText();Invalid(json.Replace("\"hordeSuper\":"+JsonUtility.ToJson(m.hordeSuper),"\"hordeSuper\":"+JsonUtility.ToJson(m.hordeSuper).Replace("\""+field+"\":"+raw,"\""+field+"\":false")));}
  foreach(var value in new[]{-1,0,1,256}){m=Mode();m.hordeConfigs[0].waves[0].superEnemyCount=value;Rpc.Validate(Json(m));count++;}
  foreach(var missing in new[]{false,true}){m=Mode();m.hordeSuper=null;foreach(var p in m.hordeConfigs)p.superDoorRules=null;json=Json(m);if(missing)json=json.Replace("\"hordeSuper\":null,","");Check(Call(json).Contains("\"verified\":true"),"legacy save");Check(LayoutEditorLevelAdminApi.Saved.hordeSuper==null,"legacy remains null");Check(Json(LayoutEditorLevelAdminApi.Saved).Contains("\"hordeSuper\":null"),"null output");}
  m=Mode();json=Json(m);LayoutEditorLevelAdminApi.Corrupt="float";Check(Call(json).Contains("\"verified\":true"),"float tolerance");
  foreach(var corruption in new[]{"scale","null","rule","wave"}){LayoutEditorLevelAdminApi.Corrupt=corruption;var before=LayoutEditorLevelAdminApi.Writes;var response=Call(json);Check(response.Contains("READBACK_FAILED")&&response.Contains("acknowledged"),"detect "+corruption);Check(LayoutEditorLevelAdminApi.Writes==before+1,"no retry");}
  LayoutEditorLevelAdminApi.Corrupt="enabled";m.hordeSuper=null;Check(Call(Json(m)).Contains("READBACK_FAILED"),"detect legacy enable");
  LayoutEditorLevelAdminApi.Corrupt=null;m=Queues();json=Json(m);Check(Call(json).Contains("\"verified\":true"),"queue empty arrays compiled");
  foreach(var p in LayoutEditorLevelAdminApi.Saved.hordeConfigs){var w=p.waves[0];Check(w.doorQueues[0].doorPath=="Root/A","queue ordinal");Check(w.enemyGuids.Length==4&&w.enemyGuids[0]=="c9d50a79716f8c84f990d6c36c8ca5cf"&&w.enemyGuids[1]==w.enemyGuids[0]&&w.enemyGuids[2]=="665f525a4078ed6419ad063d67556adc"&&w.enemyGuids[3]==w.enemyGuids[2],"tier1 bread and tier2/3 apple");Check(w.spawnTimes[0]==100&&w.spawnTimes[1]==10&&w.spawnTimes[2]==13&&w.spawnTimes[3]==16,"per door times not sorted globally");}
  Check(Call(json.Replace("\"enemyGuids\":[],","").Replace("\"spawnTimes\":[],","")).Contains("\"verified\":true"),"queue omitted arrays compiled");
  m.enemies=new[]{new IngredientEntryDto{guid="catalog"}};Check(Rpc.Direct(m).Contains("\"verified\":true"),"direct compile before validation");Check(m.hordeConfigs[0].waves[0].enemyGuids.Length==0&&m.hordeConfigs[0].waves[0].doorQueues[0].doorPath=="Root/Z"&&m.enemies.Length==1,"caller unchanged including catalog");
  Check(Rpc.Read().Contains("\"doorQueues\":[")&&Rpc.Read().Contains("665f525a4078ed6419ad063d67556adc"),"GET returns new queue schema");
  foreach(var raw in new[]{"null","true","[]","{}","\"1\"","-1","1.5","257"})Invalid(json.Replace("\"normalCount\":1","\"normalCount\":"+raw));
  foreach(var field in new[]{"level2Count","superCount","startTimeSeconds","intervalSeconds"})Invalid(json.Replace("\""+field+"\":"+(field=="intervalSeconds"?"3":field=="startTimeSeconds"?"10":"1"),"\""+field+"\":\"bad\""));
  Invalid(json.Replace("\"normalCount\":1,", ""));Invalid(json.Replace("\"startTimeSeconds\":10","\"startTimeSeconds\":86401"));Invalid(json.Replace("\"intervalSeconds\":3","\"intervalSeconds\":86400"));
  Invalid(json.Replace("\"spawnTimes\":[]","\"spawnTimes\":[86401]"));Invalid(json.Replace("\"enemyGuids\":[]","\"enemyGuids\":[\"bad\"]"));
  InvalidCall(json.Replace("\"superEnemyCount\":0","\"superEnemyCount\":1"));InvalidCall(json.Replace("\"superEnemyCount\":0","\"superEnemyCount\":-1"));InvalidCall(json.Replace("\"hordeSuper\":"+JsonUtility.ToJson(m.hordeSuper),"\"hordeSuper\":null"));
  InvalidCall(json.Replace("\"doorPath\":\"Root/Z\"","\"doorPath\":\"Root/A\""));
   var zero=Queues();zero.hordeConfigs[0].waves[0].doorQueues[1].normalCount=0;zero.hordeConfigs[0].waves[0].doorQueues[1].startTimeSeconds=0;zero.hordeConfigs[0].waves[0].doorQueues[1].intervalSeconds=86400;
   Check(HttpCall(Json(zero)).Contains("\"verified\":true"),"zero door row accepted over real HTTP production RPC");Check(LayoutEditorLevelAdminApi.Saved.hordeConfigs[0].waves[0].doorQueues.Length==2&&LayoutEditorLevelAdminApi.Saved.hordeConfigs[0].waves[0].enemyGuids.Length==3,"zero row retained without events");Check(Rpc.Read().Contains("\"doorQueues\":["),"zero row GET");
   foreach(var row in zero.hordeConfigs[0].waves[0].doorQueues)row.normalCount=row.level2Count=row.superCount=0;var zeroWrites=LayoutEditorLevelAdminApi.Writes;Check(HttpCall(Json(zero)).Contains("INVALID_ARGUMENT")&&LayoutEditorLevelAdminApi.Writes==zeroWrites,"real HTTP rejects all zero before save");
   var idle=Queues();foreach(var p in idle.hordeConfigs)p.superDoorRules=new[]{new HordeSuperDoorRuleDto{doorPath="Old/../Unused",firstWave=0,everyNWaves=0,count=-1,intervalSeconds=-1}};Check(HttpCall(Json(idle)).Contains("\"verified\":true"),"idle rules retained over HTTP");Check(Rpc.Read().Contains("Old/../Unused"),"idle rule GET accepts saved draft");
  var excess=Queues();excess.hordeConfigs[0].waves[0].doorQueues[0].normalCount=254;excess.hordeConfigs[0].waves[0].doorQueues[0].intervalSeconds=0;InvalidCall(Json(excess));
  foreach(var corruption in new[]{"queue","array","legacy-apples","time","drop"}){LayoutEditorLevelAdminApi.Corrupt=corruption;var before=LayoutEditorLevelAdminApi.Writes;Check(Call(json).Contains("READBACK_FAILED"),"queue detect "+corruption);Check(LayoutEditorLevelAdminApi.Writes==before+1,"queue no retry");}
  LayoutEditorLevelAdminApi.Corrupt="legacy-apples";
  var legacyRead=System.Text.Json.JsonDocument.Parse(Rpc.Read()).RootElement;
  var legacyWave=legacyRead.GetProperty("hordeConfigs")[3].GetProperty("waves")[0];
  Check(legacyWave.GetProperty("enemyGuids")[0].GetString()=="665f525a4078ed6419ad063d67556adc","read-only RPC preserves old all-apple arrays");
  LayoutEditorLevelAdminApi.Corrupt=null;
  var opening=Queues();opening.hordeConfigs[0].waves[0].doorQueues[0].normalCount=0;
  var openingWrites=LayoutEditorLevelAdminApi.Writes;
  var openingError=HttpCall(Json(opening));Check(openingError.Contains("INVALID_ARGUMENT")&&openingError.Contains("not_started"),"HTTP rejects double-dish first tier before any write");
  Check(LayoutEditorLevelAdminApi.Writes==openingWrites,"opening preflight has no write");
  LayoutEditorLevelAdminApi.Saved=LayoutEditorLevelModeStore.ParseJson(Json(opening));Check(Rpc.Read().Contains("verified")==false&&Rpc.Read().Contains("665f525a4078ed6419ad063d67556adc"),"GET still reads legacy double opening without migration");
  opening.hordeConfigs[0].waves[0].doorQueues[1].startTimeSeconds=0;Check(HttpCall(Json(opening)).Contains("verified"),"later door may open with double dish");
  opening.hordeConfigs[0].waves[0].doorQueues[0].startTimeSeconds=0;Check(HttpCall(Json(opening)).Contains("verified"),"equal-time later ordinal door cannot open first");
  opening.hordeConfigs[0].waves[0].doorQueues[0].normalCount=1;opening.hordeConfigs[0].waves[0].doorQueues[1].normalCount=0;opening.hordeConfigs[0].waves[0].doorQueues[1].level2Count=1;opening.hordeConfigs[0].waves[0].doorQueues[1].startTimeSeconds=2;InvalidCall(Json(opening));
  opening.hordeConfigs[0].waves[0].doorQueues[1].normalCount=1;
  opening.hordeConfigs[0].waves[0].doorQueues[0].normalCount=1;opening.hordeConfigs[0].waves[0].doorQueues[0].intervalSeconds=0;Check(HttpCall(Json(opening)).Contains("verified"),"zero interval preserves single-dish predecessor");
  foreach(var dualGuid in new[]{"665F525A4078ED6419AD063D67556ADC","46ad22c225801e14c8ca372c9671ef19"}){
   opening=Mode();opening.hordeSuper=null;opening.hordeConfigs[0].waves[0].enemyGuids=new[]{dualGuid,new string('b',32)};opening.hordeConfigs[0].waves[0].spawnTimes=new[]{10,0};InvalidCall(Json(opening));
   opening.hordeConfigs[0].waves[0].enemyGuids=new[]{new string('b',32),dualGuid};InvalidCall(Json(opening));
   opening.hordeConfigs[0].waves[0].spawnTimes=new[]{0,0};Check(Call(Json(opening)).Contains("verified"),"later same-time native double cannot precede earlier single");
  }
  opening=Queues();opening.hordeSuper.recipeCount=2;var firstQueue=opening.hordeConfigs[0].waves[0].doorQueues[0];firstQueue.normalCount=0;firstQueue.level2Count=0;firstQueue.superCount=1;InvalidCall(Json(opening));
  opening.hordeSuper.recipeCount=5;Check(Call(Json(opening)).Contains("verified"),"five-dish super opening is not forbidden by double-dish rule");
  opening=Queues();opening.hordeSuper.recipeCount=2;foreach(var row in opening.hordeConfigs[0].waves[0].doorQueues){row.normalCount=row.doorPath=="Root/A"?0:1;row.level2Count=0;row.superCount=row.doorPath=="Root/A"?1:0;row.startTimeSeconds=row.doorPath=="Root/A"?2:0;}InvalidCall(Json(opening));
  opening=Mode();opening.hordeSuper.recipeCount=2;InvalidCall(Json(opening));
  foreach(var empty in new[]{"null","[]"}){m=Mode();json=Json(m).Replace("\"doorQueues\":null","\"doorQueues\":"+empty);Check(Call(json).Contains("\"verified\":true"),"empty queue legacy");}
  SmartChecks();
  InPlaceRpcChecks();
  Console.WriteLine("PASS "+count+" HTTP Horde C#4 assertions");Console.WriteLine(LayoutEditorMcpApi.ToolsJson());
 }
}`.replace("__DTOS__", dtos).replace("__STORE__", storeMethods).replace("__BAKE__", bakeMethods).replace("__METHODS__", methods).replace("__PREVIEW_JSON__", block(smart, "public static string ToPreviewJson("));
  const temp = mkdtempSync(join(tmpdir(), "oc2-http-horde-"));
  try {
    writeFileSync(join(temp, "NuGet.Config"), "<configuration><packageSources><clear /></packageSources></configuration>");
    writeFileSync(join(temp, "Program.cs"), harness);
    writeFileSync(join(temp, "Checks.csproj"), `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo><NuGetAudit>false</NuGetAudit></PropertyGroup><ItemGroup><Compile Include="${new URL("LayoutEditorMcpApi.cs", editor).pathname}" /></ItemGroup></Project>`);
    let output;
    try { output = execFileSync("dotnet", ["run", "--project", join(temp, "Checks.csproj")], { encoding: "utf8", timeout: 110000 }); }
    catch (error) { throw new Error(`${error.stdout}\n${error.stderr}`); }
    assert.match(output, /PASS \d+ HTTP Horde C#4 assertions/);
    console.log(output.match(/PASS \d+ HTTP Horde C#4 assertions/)[0]);
    const tools = JSON.parse(output.trim().split("\n").at(-1));
    const schema = tools.find(t => t.name === "oc2_save_level_mode_config").inputSchema;
    const require = createRequire(import.meta.url);
    const sdkRequire = createRequire(require.resolve("@modelcontextprotocol/sdk/server/index.js"));
    const Ajv = sdkRequire("ajv/dist/2020.js").default;
    const ajv = new Ajv({ strict: false });
    const valid = ajv.compile(schema);
    const zeroRowSchema = schema.properties.config.properties.hordeConfigs.items.properties.waves.items.properties.doorQueues.items;
    assert.equal(ajv.compile(zeroRowSchema)({ doorPath: "Root/Idle", normalCount: 0, level2Count: 0, superCount: 0, startTimeSeconds: 0, intervalSeconds: 86400 }), true);
    const external = ajv.compile(JSON.parse(readFileSync(new URL("../schemas/level-mode.schema.json", import.meta.url), "utf8")));
    const settings = { targetHealth: 300, repairCost: 450, recipeCount: 5, scale: 2, targetDamage: 90, kitchenDamage: 14 };
    const rule = { doorPath: "Root/Door", firstWave: 1, everyNWaves: 2, count: 1, intervalSeconds: 0 };
    const wave = { id: "w1", intervalSeconds: 0, recipeGuids: ["a".repeat(32)], enemyGuids: ["b".repeat(32)], spawnTimes: [0] };
    const config = { assetPath: "Assets/LevelSets/test/data/one/info.asset", gameMode: "Horde", targetHealth: 100, kitchenHealth: 200, targetRepairSpeed: 0, targetRepairThreshold: 0, minOrderCount: 1, maxOrderCount: 3, hordeConfigs: Array.from({ length: 4 }, () => ({ targetRepairCostMax: 0, waves: [wave], superDoorRules: [rule] })) };
    const candidates = [config, { ...config, hordeSuper: null }, { ...config, hordeSuper: settings }];
    for (const raw of [[], false, "2", 0, {}, { ...settings, scale: "2" }, { ...settings, extra: 1 }]) candidates.push({ ...config, hordeSuper: raw });
    for (const doorPath of ["Root/Door", "Root/超级门", "Root\\Door", "/Root", "Root/", "Root//Door", "Root/../Door", "Root/./Door", " Root/Door", "Root/ Door", "Root /Door", "Root/Door ", "Root/\u0085Door"]) candidates.push({ ...config, hordeConfigs: config.hordeConfigs.map(p => ({ ...p, superDoorRules: [{ ...rule, doorPath }] })) });
    for (const superEnemyCount of [-2, -1, 0, 256, 257, null, "1", 1.5]) candidates.push({ ...config, hordeConfigs: config.hordeConfigs.map(p => ({ ...p, waves: [{ ...wave, superEnemyCount }] })) });
    const queue = { doorPath: "Root/A", normalCount: 1, level2Count: 1, superCount: 0, intervalSeconds: 5, startTimeSeconds: 0 };
    for (const doorQueues of [null, [], [queue], [{ ...queue, normalCount: 0, level2Count: 0 }], [{ ...queue, startTimeSeconds: 0.5 }], [{ ...queue, extra: true }], [null], "bad"]) {
      for (const arrays of [{ enemyGuids: [], spawnTimes: [] }, { enemyGuids: wave.enemyGuids, spawnTimes: wave.spawnTimes }, {}]) {
        const { enemyGuids: _e, spawnTimes: _t, ...baseWave } = wave;
        candidates.push({ ...config, hordeSuper: settings, hordeConfigs: config.hordeConfigs.map(p => ({ ...p, waves: [{ ...baseWave, ...arrays, doorQueues, superEnemyCount: 0 }] })) });
      }
    }
    for (const hordeSuper of [undefined, null, settings]) for (const superEnemyCount of [-1, 0, 1]) {
      candidates.push({ ...config, ...(hordeSuper === undefined ? {} : { hordeSuper }), hordeConfigs: config.hordeConfigs.map(p => ({ ...p, waves: [{ ...wave, doorQueues: [queue], superEnemyCount }] })) });
    }
    for (const queued of [true, false]) candidates.push({ ...config, hordeSuper: settings, hordeConfigs: config.hordeConfigs.map(p => ({ ...p, superDoorRules: [{ doorPath: "Old/../Unused", firstWave: 0, everyNWaves: 0, count: -1, intervalSeconds: -1 }], waves: [{ ...wave, ...(queued ? { doorQueues: [queue] } : {}) }] })) });
    const smartProfile = { version: 1, waveCount: 3, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5,
    players: [70, 80, 90, 100].map(difficulty => ({ difficulty, waves: [{ waveId: "w1", difficultyOffset: -5,
        overrideTiming: false, firstSpawnDelaySeconds: 0, staggerMinSeconds: 0, staggerMaxSeconds: 0,
        authoringHash: "a".repeat(64), sourceHash: "b".repeat(64) }] })) };
    const legacyShell = { version: 1, waveCount: 9, firstSpawnDelaySeconds: 5, staggerMinSeconds: 2, staggerMaxSeconds: 5 };
    for (const hordeSmartConfig of [null, {}, legacyShell, { ...legacyShell, players: [] }, { ...legacyShell, players: null },
      { version: 1 }, { players: [] }, { ...legacyShell, firstSpawnDelaySeconds: 6, players: [] }, smartProfile, { ...smartProfile, version: 2 }, { ...smartProfile, players: [] },
      { ...smartProfile, players: smartProfile.players.map(p => ({ ...p, difficulty: 101 })) },
      { ...smartProfile, players: smartProfile.players.map(p => ({ ...p, waves: [{ ...p.waves[0], overrideTiming: true }] })) },
      { ...smartProfile, players: smartProfile.players.map(p => ({ ...p, waves: [{ ...p.waves[0], overrideTiming: true, staggerMinSeconds: 2, staggerMaxSeconds: 5 }] })) }]) {
      candidates.push({ ...config, hordeSmartConfig });
    }
    for (const spawnAfterIntro of [true, false, null, 0, "true"]) for (const doorQueues of [undefined, [queue]]) {
      candidates.push({ ...config, hordeSuper: settings, hordeConfigs: config.hordeConfigs.map(p => ({ ...p,
        waves: [{ ...wave, spawnAfterIntro, ...(doorQueues ? { doorQueues } : {}) }] })) });
    }
    for (const candidate of candidates) assert.equal(valid({ config: candidate, confirm: true }), external(candidate), JSON.stringify(candidate));
    assert.equal(valid({ config: { ...config, hordeSmartConfig: smartProfile }, confirm: true }), true,
      "non-overridden generated records serialize unused timing as zero and remain valid");
    const previewTool = tools.find(t => t.name === "oc2_preview_horde_smart_config");
    assert.equal(previewTool.sideEffect, "read");
    assert.equal(previewTool.safeToRetry, true);
    const previewValid = ajv.compile(previewTool.inputSchema);
    const stdioPreviewValid = ajv.compile(modeToolDefinitions.find(t => t.name === previewTool.name).inputSchema);
    const input = { config, settings: smartProfile, scope: "all" };
    for (const candidate of [input, { ...input, scope: "player", playerIndex: 2 }, { ...input, scope: "wave", playerIndex: 2, waveId: "w1" },
      { ...input, scope: "inspect" }, { ...input, settings: null }, { ...input, settings: {} }, { ...input, settings: legacyShell },
      { ...input, settings: { ...legacyShell, players: [] } }, { ...input, settings: { ...smartProfile, version: 2 } },
      { ...input, scope: "bad" }, { ...input, playerIndex: "2" }, { ...input, playerIndex: 4 }, { ...input, unknown: true },
      { ...input, expectedSourceHash: "bad" }, { ...input, expectedSourceHash: "a".repeat(64) }, { ...input, recipeGuids: ["a".repeat(32)] }]) {
      assert.equal(previewValid(candidate), stdioPreviewValid(candidate), `HTTP/stdio preview schema mismatch: ${JSON.stringify(candidate)}`);
    }
    assert.equal(previewValid(input), true);
    assert.equal(previewValid({ ...input, settings: null }), false, "preview requires an explicit settings object");
    assert.match(http, /WriteJson\(response, 200, LayoutEditorLevelModeStore\.ToJson\(\s*LayoutEditorLevelAdminApi\.GetLevelModeConfig/);
  } finally { rmSync(temp, { recursive: true, force: true }); }
});
