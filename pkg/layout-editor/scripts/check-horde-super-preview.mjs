// Compile the actual Editor preview with C# 4 mocks; never touch catalog/build outputs.
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const source = fs.readFileSync(path.join(root, "Assets/Editor/LayoutEditor/LayoutEditorHordeSuperPreview.cs"), "utf8");
assert(!source.includes("EditorApplication.update"), "Preview must not poll the scene each frame");
assert(!source.includes("m_targetRadius") && !source.includes("m_spawnRadius"), "Preview leaves native radius baselines intact");
const harness = `
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using LevelEditor;
using LevelEditorStub;
namespace UnityEngine {
 public class Object { public static T[] FindObjectsOfType<T>() { return new T[0]; } }
 public class Component:Object { public GameObject gameObject; public Transform transform {get{return gameObject.transform;}} public T[] GetComponents<T>() where T:Component {return gameObject.GetComponents<T>();} }
 public class Transform { public Transform parent; public Vector3 localScale=Vector3.one; }
 public class GameObject:Object {
  public Transform transform=new Transform(); public List<Component> components=new List<Component>();
  public T[] GetComponents<T>() where T:Component {return components.FindAll(delegate(Component c){return c is T;}).ConvertAll<T>(delegate(Component c){return (T)c;}).ToArray();}
 }
 public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} public static Vector3 one {get{return new Vector3(1,1,1);}} public static Vector3 operator *(Vector3 v,float f){return new Vector3(v.x*f,v.y*f,v.z*f);} }
 public static class Debug {public static void LogWarning(string s){throw new Exception(s);}}
}
namespace UnityEngine.SceneManagement { public struct Scene {} }
namespace UnityEditor.SceneManagement {
 public enum OpenSceneMode {Single} public static class EditorSceneManager { public static Action<UnityEngine.SceneManagement.Scene,OpenSceneMode> sceneOpened; }
}
namespace UnityEditor {
 public class InitializeOnLoadAttribute:Attribute {}
 public enum PlayModeStateChange {ExitingEditMode,EnteredEditMode}
 public static class EditorApplication {public static bool isPlayingOrWillChangePlaymode; public static Action delayCall; public static Action<PlayModeStateChange> playModeStateChanged;}
 public static class AssemblyReloadEvents {public static Action beforeAssemblyReload;}
 public static class EditorUtility {public static Component persistent;public static bool IsPersistent(Component c){return c==persistent;}}
 public static class SceneView {public static void RepaintAll(){}}
}
namespace HarmonyLib {
 public class HarmonyMethod { public HarmonyMethod(System.Reflection.MethodInfo m){if(m==null)throw new Exception("Missing postfix");} }
 public class Harmony {public static System.Reflection.MethodInfo patched; public Harmony(string id){} public void Patch(System.Reflection.MethodInfo target,HarmonyMethod postfix){if(target==null)throw new Exception("Missing target");patched=target;}}
}
namespace LevelEditorStub {public class SpecificPseudoPrefabTag:Component {public string prefabTag;}}
namespace LevelEditor {public class PseudoPrefab:Component {public GameObject childGameObject;public void ResetChild(){}} public class PseudoPrefabServingStationHorde:PseudoPrefab {}}
public static class LayoutEditorPseudoReload {public static bool ExportBuildInProgress;}
public static class LayoutEditorDispenserIconFix {public static Action AfterRandomCrateSync;}
class Program {
 static int checks;
 static void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
 static bool Same(Vector3 a,Vector3 b){return a.x==b.x && a.y==b.y && a.z==b.z;}
 static void Main(){
  var wrapper=new GameObject();var child=new GameObject();child.transform.parent=wrapper.transform;
  var original=new Vector3(0.5f,1.5f,2);child.transform.localScale=original;
  var pseudo=new PseudoPrefabServingStationHorde{gameObject=wrapper,childGameObject=child};wrapper.components.Add(pseudo);
  var tag=new SpecificPseudoPrefabTag{gameObject=wrapper,prefabTag="Other|"};wrapper.components.Add(tag);
  LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(child.transform.localScale,original),"ordinary unchanged");
  tag.prefabTag="HordeSuperDoor|";
  var postfix=typeof(LayoutEditorHordeSuperPreview).GetMethod("AfterResetChild",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
  for(int i=0;i<20;i++){postfix.Invoke(null,new object[]{pseudo});Check(Same(child.transform.localScale,original*2f),"reset and reload idempotent");LayoutEditorDispenserIconFix.AfterRandomCrateSync();}
  Check(HarmonyLib.Harmony.patched.Name=="ResetChild","patch real ResetChild entry");
  Check(Same(wrapper.transform.localScale,Vector3.one),"wrapper scale untouched");
  Vector3 baseline;Check(LayoutEditorHordeSuperPreview.TryGetOriginalChildScale(wrapper,child,out baseline)&&Same(baseline,original),"runtime baseline bridge");
  tag.prefabTag="Other|";LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(child.transform.localScale,original),"removing tag restores baseline");
  tag.prefabTag="HordeSuperDoor|";LayoutEditorHordeSuperPreview.Apply(pseudo);
  EditorApplication.playModeStateChanged(PlayModeStateChange.ExitingEditMode);
  Check(Same(child.transform.localScale,original),"restore before runtime captures geometry");
  EditorApplication.isPlayingOrWillChangePlaymode=true;LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(child.transform.localScale,original),"play mode leaves runtime child alone");
  child.transform.localScale=original*2f;LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(child.transform.localScale,original*2f),"runtime 2x cannot become 4x");
  EditorApplication.isPlayingOrWillChangePlaymode=false;child.transform.localScale=original;
  LayoutEditorPseudoReload.ExportBuildInProgress=true;LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(child.transform.localScale,original),"export gate");LayoutEditorPseudoReload.ExportBuildInProgress=false;
  EditorUtility.persistent=pseudo;LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(child.transform.localScale,original),"asset excluded");EditorUtility.persistent=null;
  LayoutEditorHordeSuperPreview.Apply(pseudo);AssemblyReloadEvents.beforeAssemblyReload();Check(Same(child.transform.localScale,original),"domain reload restores without losing baseline");
  LayoutEditorHordeSuperPreview.Apply(pseudo);var replacement=new GameObject();replacement.transform.parent=wrapper.transform;replacement.transform.localScale=new Vector3(3,2,1);pseudo.childGameObject=replacement;
  LayoutEditorHordeSuperPreview.Apply(pseudo);Check(Same(replacement.transform.localScale,new Vector3(6,4,2)),"new child uses own baseline");
  Check(!LayoutEditorHordeSuperPreview.TryGetOriginalChildScale(wrapper,child,out baseline),"stale child cannot claim baseline");
  LayoutEditorHordeSuperPreview.RestoreAll();Check(Same(replacement.transform.localScale,new Vector3(3,2,1)),"replacement restores own baseline");
  Console.WriteLine("PASS Editor preview: "+checks+" C#4 checks; event hooks, 20 resets, scale baselines, play/export/asset guards.");
 }
}
`;
const dir = fs.mkdtempSync(path.join(os.tmpdir(), "horde-super-preview-"));
try {
  fs.writeFileSync(path.join(dir, "Preview.cs"), source);
  fs.writeFileSync(path.join(dir, "Program.cs"), harness);
  fs.writeFileSync(path.join(dir, "check.csproj"), '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup></Project>');
  const result = spawnSync("dotnet", ["run", "--project", path.join(dir, "check.csproj"), "--verbosity", "quiet"], { encoding: "utf8", timeout: 120000 });
  process.stdout.write(result.stdout ?? "");
  process.stderr.write(result.stderr ?? "");
  assert.equal(result.status, 0, "C#4 Editor preview failed");
} finally {
  fs.rmSync(dir, { recursive: true, force: true });
}
