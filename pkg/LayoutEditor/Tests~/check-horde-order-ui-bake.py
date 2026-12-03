#!/usr/bin/env python3
"""Execute the production C#4 Horde order-UI bake with narrow Unity doubles."""
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[4]
SOURCE = ROOT / 'Assets/Editor/LayoutEditor/LayoutEditorHordeOrderUIBake.cs'

HARNESS = r'''
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using LevelEditorStub;
using UnityEditor;
namespace UnityEngine {
 public class Object { public string path; public bool persistent; }
 public class Component:Object {
  public GameObject gameObject;
  public T[] GetComponents<T>() where T:Component {return gameObject.GetComponents<T>();}
 }
 public class GameObject:Object {
  public string name; public bool active=true; public Scene scene;
  public List<Component> components=new List<Component>();
  public List<GameObject> children=new List<GameObject>();
  public T AddComponent<T>() where T:Component,new() {var c=new T{gameObject=this};components.Add(c);return c;}
  public T GetComponent<T>() where T:Component {foreach(var c in components)if(c is T)return (T)c;return null;}
  public T[] GetComponents<T>() where T:Component {var result=new List<T>();foreach(var c in components)if(c is T)result.Add((T)c);return result.ToArray();}
  public T[] GetComponentsInChildren<T>(bool inactive) where T:Component {
   var result=new List<T>();if(inactive||active)result.AddRange(GetComponents<T>());
   foreach(var child in children)if(inactive||child.active)result.AddRange(child.GetComponentsInChildren<T>(inactive));
   return result.ToArray();
  }
 }
 public static class Application { public static bool isPlaying; public static bool isEditor=true; }
}
namespace UnityEngine.SceneManagement {
 public class Scene {
  public string path;public bool isLoaded=true,dirty;public List<GameObject> roots=new List<GameObject>();
  public bool IsValid(){return path!=null;} public GameObject[] GetRootGameObjects(){return roots.ToArray();}
 }
}
namespace LevelEditorStub {
 public class PseudoPrefabSO:UnityEngine.Object {public string bundleName,assetPath;}
 public class PseudoPrefabStub:Component {public PseudoPrefabSO pseudoPrefabSO;}
 public class PseudoPrefabServingStationHordeStub:PseudoPrefabStub {}
 public class SpecificPseudoPrefabTag:Component {public string prefabTag;}
 public class PseudoPrefabManagerStub:Component {public LevelInfoSO levelInfo;}
 public class LevelInfoSO:UnityEngine.Object {public enum LevelType {Campaign,Dynamic,Horde} public LevelType levelType=LevelType.Horde;public string sceneName;}
}
namespace UnityEditor {
 public static class AssetDatabase {public static string GetAssetPath(UnityEngine.Object obj){return obj.path??"";}}
 public static class EditorUtility {
  public static int DirtyCalls;public static bool IsPersistent(UnityEngine.Object obj){return obj.persistent;}
  public static void SetDirty(UnityEngine.Object obj){DirtyCalls++;}
 }
 public static class Undo {
  public static int AddCalls;
  public static T AddComponent<T>(GameObject go) where T:Component,new(){AddCalls++;return go.AddComponent<T>();}
 }
}
namespace UnityEditor.SceneManagement {public static class EditorSceneManager {
 public static int DirtyCalls;public static void MarkSceneDirty(Scene scene){scene.dirty=true;DirtyCalls++;}
}}
public static class Program {
 static int checks;
 static void Check(bool condition,string message){checks++;if(!condition)throw new Exception(message);}
 static GameObject Add(Scene scene,string name){var go=new GameObject{name=name,scene=scene};scene.roots.Add(go);return go;}
 static Scene Level(string setName,string sceneName,LevelInfoSO.LevelType mode){
  var scene=new Scene{path="Assets/LevelSets/"+setName+"/scenes/"+sceneName+".unity"};
  Add(scene,"Manager").AddComponent<PseudoPrefabManagerStub>().levelInfo=new LevelInfoSO{
   path="Assets/LevelSets/"+setName+"/data/"+sceneName+"/LevelInfoSO.asset",sceneName=sceneName,levelType=mode};
  return scene;
 }
 static GameObject Door(Scene scene,string name){
  var go=Add(scene,name);go.AddComponent<PseudoPrefabServingStationHordeStub>().pseudoPrefabSO=new PseudoPrefabSO{
   bundleName="bundle297",assetPath="Assets/downloadablecontent/dlc07/dlc_assets/prefabs/shared kitchen/horde/Service_Window.prefab"};return go;
 }
 static SpecificPseudoPrefabTag Tag(GameObject go,string text){var tag=go.AddComponent<SpecificPseudoPrefabTag>();tag.prefabTag=text;return tag;}
 static int Count(GameObject go){int count=0;foreach(var tag in go.GetComponents<SpecificPseudoPrefabTag>())if(tag.prefabTag=="HordeOrderUI|")count++;return count;}
 public static void Main(){
  var scene=Level("web_test","horde",LevelInfoSO.LevelType.Horde);
  var normal=Door(scene,"Custom name");var inactive=Door(scene,"Inactive");inactive.active=false;
  var existing=Tag(normal,"HordeSuperDoor|");var unrelated=Tag(normal,"Other|payload");
  var persistent=Door(scene,"Persistent");persistent.persistent=true;
  var persistentStub=Door(scene,"Persistent component");persistentStub.GetComponent<PseudoPrefabServingStationHordeStub>().persistent=true;
  var wrongSource=Door(scene,"Service_Window");wrongSource.GetComponent<PseudoPrefabServingStationHordeStub>().pseudoPrefabSO.bundleName="custom";
  var wrongAsset=Door(scene,"Service_Window");wrongAsset.GetComponent<PseudoPrefabServingStationHordeStub>().pseudoPrefabSO.assetPath="Assets/fake/Service_Window.prefab";
  var nameOnly=Add(scene,"Service_Window");nameOnly.AddComponent<PseudoPrefabStub>().pseudoPrefabSO=normal.GetComponent<PseudoPrefabServingStationHordeStub>().pseudoPrefabSO;
  var nullSource=Door(scene,"Null source");nullSource.GetComponent<PseudoPrefabServingStationHordeStub>().pseudoPrefabSO=null;
  var other=Level("web_test","other",LevelInfoSO.LevelType.Horde);var foreign=Door(other,"Other scene");scene.roots.Add(foreign);
  Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(scene)&&!scene.dirty,"unprepared native wrappers do not opt in during reads");
  Check(LayoutEditorHordeOrderUIBake.PrepareScene(scene)==2,"only native same-scene live and inactive wrappers receive markers");
  Check(LayoutEditorHordeOrderUIBake.HasPreparedDoors(scene),"baked marker is discoverable");
  Check(Count(normal)==1&&Count(inactive)==1,"inactive wrappers remain eligible when reenabled");
  Check(normal.GetComponents<SpecificPseudoPrefabTag>().Length==3&&existing.prefabTag=="HordeSuperDoor|"&&unrelated.prefabTag=="Other|payload","existing tags are preserved");
  Check(Count(persistent)==0&&Count(persistentStub)==0&&Count(wrongSource)==0&&Count(wrongAsset)==0&&Count(nameOnly)==0&&Count(nullSource)==0&&Count(foreign)==0,"assets, foreign scenes and fake names are excluded");
  Check(scene.dirty&&Undo.AddCalls==2&&EditorUtility.DirtyCalls==2,"persistent apply is undoable and dirty");
  scene.dirty=false;Check(LayoutEditorHordeOrderUIBake.PrepareScene(scene)==0&&!scene.dirty,"repeated bake is a clean no-op");
  Check(!LayoutEditorHordeOrderUIBake.PrepareDoor(null)&&!LayoutEditorHordeOrderUIBake.PrepareDoor(persistent),"single-door guards");
  var single=Door(scene,"Apply");Check(LayoutEditorHordeOrderUIBake.PrepareDoor(single)&&!LayoutEditorHordeOrderUIBake.PrepareDoor(single),"single apply is idempotent");
  var normalized=Door(scene,"Normalized SO");var so=normalized.GetComponent<PseudoPrefabServingStationHordeStub>().pseudoPrefabSO;so.bundleName=so.bundleName.ToUpperInvariant();so.assetPath=so.assetPath.ToUpperInvariant().Replace('/','\\');
  Check(LayoutEditorHordeOrderUIBake.PrepareDoor(normalized),"native SO case and slashes normalize");
  var configured=Door(scene,"Existing marker");Tag(configured,"HordeOrderUI|future");
  Check(!LayoutEditorHordeOrderUIBake.PrepareDoor(configured)&&configured.GetComponents<SpecificPseudoPrefabTag>().Length==1,"recognized marker payload is retained");
  foreach(var mode in new[]{LevelInfoSO.LevelType.Campaign,LevelInfoSO.LevelType.Dynamic}){var non=Level("web","non",mode);var door=Door(non,"Window");Check(LayoutEditorHordeOrderUIBake.PrepareScene(non)==0&&Count(door)==0&&!non.dirty,"non Horde is untouched");}
  var invalid=Level("web","invalid",LevelInfoSO.LevelType.Horde);Door(invalid,"Window");invalid.isLoaded=false;Check(LayoutEditorHordeOrderUIBake.PrepareScene(invalid)==0,"unloaded scene excluded");invalid.isLoaded=true;invalid.path="Assets/Template/horde/s_template_horde.unity";Check(LayoutEditorHordeOrderUIBake.PrepareScene(invalid)==0,"upstream template excluded");
  var mismatch=Level("web","mismatch",LevelInfoSO.LevelType.Horde);Door(mismatch,"Window");mismatch.roots[0].GetComponent<PseudoPrefabManagerStub>().levelInfo.sceneName="elsewhere";Check(LayoutEditorHordeOrderUIBake.PrepareScene(mismatch)==0,"manager scene identity required");
  var wrongSet=Level("web","wrongSet",LevelInfoSO.LevelType.Horde);Door(wrongSet,"Window");wrongSet.roots[0].GetComponent<PseudoPrefabManagerStub>().levelInfo.path="Assets/LevelSets/foreign/data/wrongSet/LevelInfoSO.asset";Check(LayoutEditorHordeOrderUIBake.PrepareScene(wrongSet)==0,"manager set identity required");
  var multiple=Level("web","multiple",LevelInfoSO.LevelType.Horde);Door(multiple,"Window");Add(multiple,"Manager 2").AddComponent<PseudoPrefabManagerStub>().levelInfo=multiple.roots[0].GetComponent<PseudoPrefabManagerStub>().levelInfo;Check(LayoutEditorHordeOrderUIBake.PrepareScene(multiple)==0,"ambiguous manager excluded");
  var noManager=new Scene{path="Assets/LevelSets/web/scenes/noManager.unity"};Door(noManager,"Window");Check(LayoutEditorHordeOrderUIBake.PrepareScene(noManager)==0,"missing manager excluded");
  var play=Level("web","play",LevelInfoSO.LevelType.Horde);var playDoor=Door(play,"Window");
  Check(LayoutEditorHordeOrderUIBake.PrepareSceneForPlay(play)==0&&Count(playDoor)==0&&!play.dirty,"play bridge cannot edit authoring scenes");
  Application.isPlaying=true;Application.isEditor=false;Check(LayoutEditorHordeOrderUIBake.PrepareSceneForPlay(play)==0,"play bridge is editor only");Application.isEditor=true;
  int undos=Undo.AddCalls,dirty=EditorUtility.DirtyCalls,sceneDirty=UnityEditor.SceneManagement.EditorSceneManager.DirtyCalls;
  Check(LayoutEditorHordeOrderUIBake.PrepareSceneForPlay(play)==1&&Count(playDoor)==1,"play scene receives marker before runtime scan");
  Check(Undo.AddCalls==undos&&EditorUtility.DirtyCalls==dirty&&UnityEditor.SceneManagement.EditorSceneManager.DirtyCalls==sceneDirty&&!play.dirty,"play bridge avoids editor Undo and dirty writes");
  Check(LayoutEditorHordeOrderUIBake.PrepareSceneForPlay(play)==0,"play bridge repeated heal is idempotent");
  var readOnly=new Scene{path="Assets/LevelSets/web/scenes/inactive.unity"};
  var parent=Add(readOnly,"Inactive parent");parent.active=false;
  var nested=new GameObject{scene=readOnly,name="Inactive nested marker",active=false};parent.children.Add(nested);
  Tag(nested,null);Tag(nested,"Other|HordeOrderUI|");
  Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"unrelated and null tags do not activate read-only detection");
  var marker=Tag(nested,"HordeOrderUI|future");
  Check(LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"read-only detection includes inactive descendants without native previews or Manager");
  Check(Undo.AddCalls==undos&&EditorUtility.DirtyCalls==dirty&&UnityEditor.SceneManagement.EditorSceneManager.DirtyCalls==sceneDirty&&!readOnly.dirty,"marker detection never mutates Undo or scene state");
  readOnly.isLoaded=false;Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"marker detection excludes unloaded scene");readOnly.isLoaded=true;
  marker.persistent=true;Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"marker detection excludes persistent component");marker.persistent=false;
  nested.persistent=true;Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"marker detection excludes persistent object");nested.persistent=false;
  nested.scene=other;Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"marker detection remains scoped to supplied scene");nested.scene=readOnly;
  marker.prefabTag="hordeorderui|";Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(readOnly),"marker prefix uses runtime ordinal identity");
  Check(!LayoutEditorHordeOrderUIBake.HasPreparedDoors(new Scene()),"marker detection excludes invalid scene");
  Console.WriteLine("Horde order UI bake: "+checks+" production checks passed");
 }
}
'''

source = SOURCE.read_text()
for forbidden in ('InitializeOnLoad', 'sceneOpened', 'playModeStateChanged', 'SaveScene(', 'SaveAssets('):
    assert forbidden not in source, 'bake must have explicit entry points only: ' + forbidden

with tempfile.TemporaryDirectory(prefix='oc2-horde-order-ui-bake-') as tmp:
    out = Path(tmp)
    (out / 'Program.cs').write_text(HARNESS)
    (out / 'Checks.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
<TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType><LangVersion>4</LangVersion>
<EnableDefaultCompileItems>false</EnableDefaultCompileItems>
</PropertyGroup><ItemGroup><Compile Include="Program.cs"/><Compile Include="''' + escape(str(SOURCE)) + '''"/></ItemGroup></Project>''')
    subprocess.run(['dotnet', 'run', '--project', str(out / 'Checks.csproj'), '--verbosity', 'quiet'],
                   cwd=out, check=True, timeout=120)
