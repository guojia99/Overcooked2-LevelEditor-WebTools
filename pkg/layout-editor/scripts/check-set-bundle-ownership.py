#!/usr/bin/env python3
"""Execute production ownership/collection with Unity doubles under C#4."""
from pathlib import Path
import os
import subprocess
import tempfile
import sys
from importlib.util import spec_from_file_location, module_from_spec

ROOT = Path(__file__).resolve().parents[2]
EDITOR = ROOT / "Assets/Editor/LayoutEditor"
spec = spec_from_file_location("preflight", Path(__file__).with_name("check-optional-bundle-preflight.py"))
module = module_from_spec(spec)
sys.dont_write_bytecode = True
spec.loader.exec_module(module)
exporter = (EDITOR / "LayoutEditorSetExporter.cs").read_text()
content = (EDITOR / "LayoutEditorCustomContentApi.cs").read_text()
methods = "\n".join(module.extract(exporter, r"    private static [^\n]+\b" + name + r"\(")
                    for name in ("AddBundleName", "CollectLevelBundleNames", "CollectBuildOwnership"))
setter = module.extract(content, r"    private static void InheritInfoBundle\(")
HARNESS = r'''
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using LevelEditorStub;
namespace UnityEngine {
 public class Object { public int id; public int GetInstanceID() { return id; } }
 public class GameObject : Object { }
 public class Component : Object { }
 public class Mesh : Object { }
 public class Texture2D : Object { }
 public class Sprite : Object { }
 public static class Debug { public static void Log(string message) {} }
}
namespace LevelEditorStub {
 public class PseudoPrefabSO : UnityEngine.Object { public string bundleName,assetPath; public UnityEngine.Object asset; }
}
namespace UnityEditor {
 public static class Unsupported { public static long GetLocalIdentifierInFile(int id) { return id; } }
 public static class Undo { public static int Writes; public static void RecordObject(UnityEngine.Object o,string label) { Writes++; } }
 public static class EditorUtility { public static HashSet<UnityEngine.Object> Dirty=new HashSet<UnityEngine.Object>(); public static void SetDirty(UnityEngine.Object o) { Dirty.Add(o); } }
 public class AssetImporter {
  public string assetBundleName = "", assetBundleVariant = "";
  public static Dictionary<string, AssetImporter> Items = new Dictionary<string, AssetImporter>();
  public static int Writes;
  public static Action OnReimport;
  public static AssetImporter GetAtPath(string p) { AssetImporter i; return Items.TryGetValue(p, out i) ? i : null; }
  public void SetAssetBundleNameAndVariant(string n, string v) { assetBundleName=n; assetBundleVariant=v; }
  public void SaveAndReimport() { Writes++; if(OnReimport!=null) OnReimport(); }
 }
 public static class AssetDatabase {
  public static Dictionary<string,string[]> Deps = new Dictionary<string,string[]>();
  public static Dictionary<string,UnityEngine.Object[]> Objects = new Dictionary<string,UnityEngine.Object[]>(StringComparer.OrdinalIgnoreCase);
  public static Dictionary<string,UnityEngine.Object> MainAssets = new Dictionary<string,UnityEngine.Object>(StringComparer.OrdinalIgnoreCase);
  public static UnityEngine.Object[] LoadAllAssetsAtPath(string path) { UnityEngine.Object[] value; return Objects.TryGetValue(path,out value)?value:new UnityEngine.Object[0]; }
  public static UnityEngine.Object LoadMainAssetAtPath(string path) { UnityEngine.Object main; if(MainAssets.TryGetValue(path,out main)) return main; var all=LoadAllAssetsAtPath(path); return all.Length>0?all[0]:null; }
  public static string GetAssetPath(UnityEngine.Object asset) { foreach(var pair in Objects) foreach(var item in pair.Value) if(item==asset) return pair.Key; return ""; }
  public static List<string> Removed = new List<string>();
  public static bool IsValidFolder(string p) { return Directory.Exists(p); }
  public static string[] GetAllAssetPaths() { var a=new string[AssetImporter.Items.Count]; AssetImporter.Items.Keys.CopyTo(a,0); return a; }
  public static string[] GetDependencies(string[] p, bool recursive) { return GetAllAssetPaths(); }
  public static string[] GetAssetBundleDependencies(string n, bool recursive) { string[] a; return Deps.TryGetValue(n,out a)?a:new string[0]; }
  public static string[] GetAssetPathsFromAssetBundle(string n) {
   var a=new List<string>(); foreach(var p in AssetImporter.Items) if(p.Value.assetBundleName==n) a.Add(p.Key); return a.ToArray();
  }
  public static void RemoveAssetBundleName(string n, bool force) { if(GetAssetPathsFromAssetBundle(n).Length!=0) throw new Exception("removed live name"); Removed.Add(n); }
 }
}
class Program {
 const string LevelSetsRoot="Assets/LevelSets";
 static int checks;
 static void Check(bool ok) { checks++; if(!ok) throw new Exception("assertion "+checks); }
 static void Asset(string p,string n,string v,bool folder) {
  if(folder) Directory.CreateDirectory(p); else { Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, ""); }
  UnityEditor.AssetImporter.Items[p]=new UnityEditor.AssetImporter { assetBundleName=n,assetBundleVariant=v };
 }
 static string Doc(int id,string body) { return "--- !u!114 &"+id+"\nMonoBehaviour:\n"+body; }
 static PseudoPrefabSO Wrapper(string path,int id,string bundle,string target,UnityEngine.Object direct) {
  Asset(path,"","",false);
  var so=new PseudoPrefabSO {id=id,bundleName=bundle,assetPath=target,asset=direct};
  AssetDatabase.Objects[path]=new UnityEngine.Object[]{so};
  File.WriteAllText(path,Doc(id,"  bundleName: "+bundle+"\n  assetPath: "+target+"\n  asset: {fileID: 0}\n"));
  return so;
 }
 static void Reject(Action action,string expected) {
  int labels=AssetImporter.Writes,undo=Undo.Writes;
  Exception caught=null; try {action();} catch(InvalidOperationException ex) {caught=ex;}
  Check(caught!=null && caught.Message.Contains(expected));
  Check(labels==AssetImporter.Writes && undo==Undo.Writes);
 }
 static void Remove(string path) {AssetDatabase.Objects.Remove(path);AssetImporter.Items.Remove(path);File.Delete(path);}
 static void Main() {
  var root="Assets/LevelSets/alpha";
  Asset(root,"old/info_old","variant",true);
  Asset(root+"/scenes","old/scenes","",true);
  Asset(root+"/scenes/s_one.unity","old/s_one","x",false);
  Asset(root+"/scenes/nested/s_two.unity","old/s_two","",false);
  Asset(root+"/custom_content","alpha/custom_content","",true);
  Asset(root+"/custom_content/model.prefab","alpha/custom_content","v",false);
  Asset(root+"/custom_recipes/recipe.asset","alpha/custom_recipes","",false);
  Asset(root+"/data/revision","old/data","",true);
  Asset("Assets/commonW5/shared.asset","commonw5","shared",false);
  Asset("Assets/LevelSets/beta/data.asset","beta/info_beta","",false);
  LayoutEditorSetBundleOwnership.Normalize("alpha");
  foreach(var p in UnityEditor.AssetImporter.Items) {
   if(!p.Key.StartsWith(root+"/") && p.Key!=root) continue;
   var expected=p.Key==root?"alpha/info_alpha":p.Key.EndsWith(".unity")?"alpha/"+Path.GetFileNameWithoutExtension(p.Key):"";
   Check(p.Value.assetBundleName==expected && p.Value.assetBundleVariant=="");
  }
  Check(UnityEditor.AssetImporter.Items["Assets/commonW5/shared.asset"].assetBundleVariant=="shared");
  Check(UnityEditor.AssetImporter.Items["Assets/LevelSets/beta/data.asset"].assetBundleName=="beta/info_beta");
  Check(UnityEditor.AssetDatabase.Removed.Contains("old/info_old.variant"));
  int writes=UnityEditor.AssetImporter.Writes;
  LayoutEditorSetBundleOwnership.Normalize("alpha"); Check(writes==UnityEditor.AssetImporter.Writes);
  var pairs=new List<KeyValuePair<string,List<string>>>();
  pairs.Add(new KeyValuePair<string,List<string>>("alpha",new List<string>(new[]{root+"/scenes/s_one.unity"})));
  var names=CollectLevelBundleNames(pairs,true);
  Check(names.Count==2 && names.Contains("alpha/info_alpha") && names.Contains("alpha/s_one"));
  pairs.Add(new KeyValuePair<string,List<string>>("beta",new List<string>()));
  var merged=CollectLevelBundleNames(pairs,false);
  Check(merged.Count==3 && merged.Contains("beta/info_beta"));
  UnityEditor.AssetDatabase.Deps["alpha/info_alpha"]=new[]{"commonw5"};
  UnityEditor.AssetDatabase.Deps["commonw5"]=new[]{"common01"};
  Check(CollectBuildOwnership(names).Count==4); Check(names.Count==2);
  Asset(root+"/custom_content/copied.prefab","common04","v",false);
  InheritInfoBundle(root+"/custom_content/copied.prefab");
  Check(UnityEditor.AssetImporter.Items[root+"/custom_content/copied.prefab"].assetBundleName=="");
  Check(UnityEditor.AssetImporter.Items[root+"/custom_content/copied.prefab"].assetBundleVariant=="");
  File.WriteAllText(root+"/custom_recipes/recipe.asset","- bundleName: old/custom_recipes\n");
  writes=UnityEditor.AssetImporter.Writes;
  bool rejected=false;
  try { LayoutEditorSetBundleOwnership.Normalize("alpha"); } catch(InvalidOperationException e) { rejected=e.Message.Contains("recipe.asset"); }
  Check(rejected); Check(writes==UnityEditor.AssetImporter.Writes);
  File.WriteAllText(root+"/custom_recipes/recipe.asset","");
  Asset(root+"/outside.unity","old/outside","",false);
  rejected=false; try { LayoutEditorSetBundleOwnership.Normalize("alpha"); } catch(InvalidOperationException) { rejected=true; }
  Check(rejected); Check(writes==UnityEditor.AssetImporter.Writes);
  UnityEditor.AssetImporter.Items.Remove(root+"/outside.unity");
  Asset(root+"/scenes/info_alpha.unity","old/collision","",false);
  rejected=false; try { LayoutEditorSetBundleOwnership.Normalize("alpha"); } catch(InvalidOperationException) { rejected=true; }
  Check(rejected); Check(writes==UnityEditor.AssetImporter.Writes);
  UnityEditor.AssetImporter.Items.Remove(root+"/scenes/info_alpha.unity");
  File.WriteAllText(root+"/custom_recipes/recipe.asset","m_bundleName: 'CUSTOM_CONTENT'\n");
  rejected=false; try { LayoutEditorSetBundleOwnership.Normalize("alpha"); } catch(InvalidOperationException) { rejected=true; }
  Check(rejected); Check(writes==UnityEditor.AssetImporter.Writes);
  File.WriteAllText(root+"/custom_recipes/recipe.asset","");
  // Exact paths are repaired into persistent direct references. Saving belongs
  // to the export barrier; validation observes the current known SO meanwhile.
  var modelPath=root+"/custom_content/model.prefab";
  var model=new UnityEngine.GameObject{id=100}; AssetDatabase.Objects[modelPath]=new UnityEngine.Object[]{model};
  var legacyPath=root+"/custom_content/model_SO.asset";
  var legacy=Wrapper(legacyPath,11400000,"old/custom_content",modelPath.ToLowerInvariant(),null);
  LayoutEditorSetBundleOwnership.Normalize("alpha");
  Check(legacy.asset==model && legacy.bundleName=="" && legacy.assetPath=="");
  Check(EditorUtility.Dirty.Contains(legacy));
  Check(File.ReadAllText(legacyPath).Contains("old/custom_content"));
  Check(!LayoutEditorSetBundleOwnership.ReadValidatedBundleReferenceText(legacyPath).Contains("old/custom_content"));
  int undos=Undo.Writes;
  LayoutEditorSetBundleOwnership.Normalize("alpha"); Check(undos==Undo.Writes);
  // Dirty current SO fields are checked even when disk has no legacy string.
  legacy.bundleName="alpha/custom_content";legacy.assetPath="";
  File.WriteAllText(legacyPath,Doc(11400000,"  bundleName: common01\n"));
  LayoutEditorSetBundleOwnership.Normalize("alpha");Check(legacy.bundleName=="" && legacy.asset==model);
  // Preserve a valid existing direct reference, including shared targets.
  var sharedPath="Assets/commonW5/shared.asset";
  var shared=new UnityEngine.Object{id=101};AssetDatabase.Objects[sharedPath]=new[]{shared};
  legacy.bundleName="alpha/custom_content";legacy.assetPath=root+"/missing.prefab";legacy.asset=shared;
  Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"conflicts");
  Check(legacy.bundleName=="alpha/custom_content" && legacy.asset==shared);
  legacy.assetPath=sharedPath.ToLowerInvariant();
  LayoutEditorSetBundleOwnership.Normalize("alpha");Check(legacy.asset==shared && legacy.bundleName=="");
  legacy.bundleName="alpha/custom_content";legacy.assetPath="";
  LayoutEditorSetBundleOwnership.Normalize("alpha");Check(legacy.asset==shared && legacy.bundleName=="");
  // Validate all candidates before mutating any wrapper or importer label.
  var brokenPath=root+"/custom_content/broken_SO.asset";
  var broken=Wrapper(brokenPath,11400001,"alpha/custom_content",root+"/missing.prefab",null);
  legacy.bundleName="alpha/custom_content";legacy.asset=model;
  Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"missing");
  Check(legacy.bundleName=="alpha/custom_content" && broken.asset==null);
  broken.assetPath=sharedPath;
  Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"inside the target set");
  broken.assetPath=modelPath;AssetDatabase.Objects[modelPath]=new UnityEngine.Object[]{model,new UnityEngine.Component{id=102}};
  AssetDatabase.MainAssets[modelPath]=null;
  Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"ambiguous");
  AssetDatabase.MainAssets.Remove(modelPath);
  LayoutEditorSetBundleOwnership.Normalize("alpha");Check(broken.asset==model && broken.bundleName=="");
  // A generic SO does not encode whether a PNG/FBX consumer needs a Sprite or
  // Mesh. A main asset must never silently replace these typed subasset loads.
  foreach(var extension in new[]{"png","fbx"}) {
   var typedPath=root+"/custom_content/typed."+extension;Asset(typedPath,"","",false);
   AssetDatabase.Objects[typedPath]=extension=="png"
    ? new UnityEngine.Object[]{new UnityEngine.Texture2D{id=201},new UnityEngine.Sprite{id=202}}
    : new UnityEngine.Object[]{new UnityEngine.GameObject{id=203},new UnityEngine.Mesh{id=204}};
   broken.bundleName="alpha/custom_content";broken.assetPath=typedPath;broken.asset=null;
   Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"ambiguous");
   Remove(typedPath);
  }
  broken.asset=model;
  AssetDatabase.Objects[modelPath]=new[]{model};Remove(brokenPath);
  // Subassets are associated with their own Unity YAML local IDs.
  var second=new PseudoPrefabSO{id=11400002,bundleName="alpha/custom_recipes",assetPath=modelPath};
  AssetDatabase.Objects[legacyPath]=new UnityEngine.Object[]{legacy,second};
  File.WriteAllText(legacyPath,Doc(11400000,"  bundleName: alpha/custom_content\n")
   +Doc(11400002,"  bundleName: alpha/custom_recipes\n"));
  LayoutEditorSetBundleOwnership.Normalize("alpha");Check(legacy.asset==model && second.asset==model);
  Check(!LayoutEditorSetBundleOwnership.ReadValidatedBundleReferenceText(legacyPath).Contains("custom_"));
  // Unknown fields and wrong IDs must not be hidden by another valid SO.
  foreach(var body in new[]{"    bundleName: alpha/custom_content\n","  m_bundleName: alpha/custom_content\n",
    "  bundleName: alpha/custom_content\n  bundleName: alpha/custom_content\n"}) {
   File.WriteAllText(legacyPath,Doc(11400000,body));
   Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"requires direct asset reference repair");
  }
  File.WriteAllText(legacyPath,Doc(999,"  bundleName: alpha/custom_content\n"));
  Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"requires direct asset reference repair");
  File.WriteAllText(legacyPath,Doc(11400000,"  bundleName: alpha/custom_content\n"));
  // Referenced wrappers owned by another set remain untouched, even if dirty.
  var outsidePath="Assets/LevelSets/beta/legacy.asset";
  var outside=Wrapper(outsidePath,11400003,"beta/custom_content",modelPath,model);
  File.WriteAllText(outsidePath,Doc(11400003,"  bundleName: common01\n"));
  Reject(delegate{LayoutEditorSetBundleOwnership.Normalize("alpha");},"outside the target set");
  Check(outside.bundleName=="beta/custom_content" && outside.asset==model);Remove(outsidePath);
  Remove(legacyPath);
  // Label reimports can replace persistent object instances. Use local IDs to
  // repair the reloaded SO and target, rather than writing to stale instances.
  legacy=Wrapper(legacyPath,11400000,"alpha/custom_content",modelPath,null);
  var staleWrapper=legacy;var staleModel=model;
  AssetImporter.Items[modelPath].assetBundleName="stale/model";
  AssetImporter.OnReimport=delegate {
   model=new UnityEngine.GameObject{id=100};AssetDatabase.Objects[modelPath]=new UnityEngine.Object[]{model};
   legacy=new PseudoPrefabSO{id=11400000,bundleName="alpha/custom_content",assetPath=modelPath};
   AssetDatabase.Objects[legacyPath]=new UnityEngine.Object[]{legacy};
   AssetImporter.OnReimport=null;
  };
  LayoutEditorSetBundleOwnership.Normalize("alpha");
  Check(legacy!=staleWrapper && model!=staleModel && legacy.asset==model && legacy.bundleName=="");
  Check(staleWrapper.asset==null && staleWrapper.bundleName=="alpha/custom_content");
  Remove(legacyPath);writes=AssetImporter.Writes;
  Asset(root+"/scenes/other/s_one.unity","duplicate","",false);
  rejected=false; try { LayoutEditorSetBundleOwnership.Normalize("alpha"); } catch(InvalidOperationException) { rejected=true; }
  Check(rejected); Check(writes==UnityEditor.AssetImporter.Writes);
  Console.WriteLine("PASS: "+checks+" ownership/partial/shared/string-reference assertions (production C#4 methods; Unity doubles)");
 }
'''

with tempfile.TemporaryDirectory(prefix="set-ownership-") as temp:
    directory = Path(temp)
    (directory / "Ownership.cs").write_text((EDITOR / "LayoutEditorSetBundleOwnership.cs").read_text())
    (directory / "Program.cs").write_text(HARNESS + methods + setter + "\n}\n")
    (directory / "Check.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo></PropertyGroup></Project>')
    (directory / "NuGet.Config").write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    result = subprocess.run(["dotnet", "run", "--project", str(directory / "Check.csproj")], cwd=temp, env=env, timeout=90)
    raise SystemExit(result.returncode)
