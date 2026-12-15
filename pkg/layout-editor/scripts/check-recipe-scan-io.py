#!/usr/bin/env python3
"""Compile production recipe IO as C#4/net35; execute it with counted real IO.

Unity asset loading, knowledge and JSON serialization are doubles. Production
scanners, full ScanRecipes and name read/write methods run on temporary files.
"""
import os
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
EDITOR = ROOT / "Assets/Editor/LayoutEditor"


def extract(source, declaration):
    matches = list(re.finditer(declaration, source))
    assert len(matches) == 1, declaration
    start = matches[0].start()
    brace = source.index("{", start)
    depth = 0
    for token in re.finditer(r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/|[{}]', source[brace:]):
        if token.group() == "{":
            depth += 1
        elif token.group() == "}":
            depth -= 1
            if depth == 0:
                return source[start:brace + token.end()]
    raise AssertionError(declaration)


HARNESS = r'''
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using File = CountedFile;
using Directory = CountedDirectory;
using StreamReader = CountedReader;
static class CountedFile {
    internal static Dictionary<string,int> Reads = new Dictionary<string,int>();
    internal static int Writes;
    internal static void Read(string p) { int n;Reads.TryGetValue(p,out n);Reads[p]=n+1; }
    public static bool Exists(string p) { return System.IO.File.Exists(p); }
    public static string ReadAllText(string p) { Read(p);return System.IO.File.ReadAllText(p); }
    public static string[] ReadAllLines(string p) { Read(p);return System.IO.File.ReadAllLines(p); }
    public static void WriteAllText(string p,string v,System.Text.Encoding e) { Writes++;System.IO.File.WriteAllText(p,v,e); }
}
static class CountedDirectory {
    internal static Dictionary<string,int> Scans = new Dictionary<string,int>();
    public static bool Exists(string p) { return System.IO.Directory.Exists(p); }
    public static string[] GetFiles(string p,string pattern,SearchOption option) {
        int n;Scans.TryGetValue(p,out n);Scans[p]=n+1;return System.IO.Directory.GetFiles(p,pattern,option);
    }
}
class CountedReader : IDisposable {
    internal static string FailAfterFirstLine;
    System.IO.StreamReader reader;string path;int lines;
    public CountedReader(string p) { CountedFile.Read(p);path=p;reader=new System.IO.StreamReader(p); }
    public string ReadLine() { if(path==FailAfterFirstLine&&lines++>0)throw new IOException("injected read failure");return reader.ReadLine(); }
    public void Dispose() { reader.Dispose(); }
}
namespace UnityEngine {
    public class Object { public string path; }
    public class ScriptableObject : Object { }
    public static class Application { public static string dataPath; }
    public static class JsonUtility {
        public static T FromJson<T>(string text) {
#if NET8_0_OR_GREATER
            return System.Text.Json.JsonSerializer.Deserialize<T>(text,new System.Text.Json.JsonSerializerOptions { IncludeFields=true });
#else
            throw new NotSupportedException();
#endif
        }
        public static string ToJson(object value,bool pretty) {
#if NET8_0_OR_GREATER
            return System.Text.Json.JsonSerializer.Serialize(value,value.GetType(),new System.Text.Json.JsonSerializerOptions { IncludeFields=true,WriteIndented=pretty });
#else
            throw new NotSupportedException();
#endif
        }
    }
}
namespace UnityEditor {
    public static class AssetDatabase {
        public static Dictionary<string,ScriptableObject> Assets=new Dictionary<string,ScriptableObject>();
        public static int Refreshes;
        public static T LoadAssetAtPath<T>(string path) where T:class { ScriptableObject so;return Assets.TryGetValue(path,out so)?so as T:null; }
        public static string GetAssetPath(UnityEngine.Object o) { return o.path; }
        public static void Refresh() { Refreshes++; }
    }
}
class PseudoPrefabSO:ScriptableObject { public string prefabName; }
class PseudoPrefabSORecipe:PseudoPrefabSO { public int score; }
class CustomRecipeSO:ScriptableObject {
    public enum RecipeType { Composite,Mixed }
    public string recipeName;public int score;public PseudoPrefabSO platingStepSO;public RecipeType type;
}
class RecipeCatalogDto { public RecipeEntryDto[] recipes; }
class RecipeEntryDto {
    public string guid,id,nameZh,nameEn,assetPath,cookingStep,platingStep,group,type,subtype,optionalKind;
    public string[] ingredients,compositionIds,cookingGroups,saladSubgroups;
    public int ingredientCount,cookingStepCount,score;public bool isCustom,intermediate,mixing;
}
static class LayoutEditorOptionalRecipe {
    public const string SandwichScriptGuid="sandwich-guid";
    public static string KindOf(CustomRecipeSO so) { return ""; }
}
static class LayoutEditorManualLookup {
    public static void TryGet(string id,out string zh,out string en) { zh=id;en=id; }
    public static void TryGetLevelSetName(string set,string id,out string zh,out string en) { TryGet(id,out zh,out en); }
}
static class LayoutEditorRecipeKnowledge {
    public static string CustomCookingStep(CustomRecipeSO so) { return ""; }
    public static List<string> CustomIngredients(CustomRecipeSO so) { return new List<string>(); }
    public static void CustomStats(CustomRecipeSO so,out int i,out int c) { i=0;c=0; }
    public static bool IsSkipped(string id) { return false; }
    public static bool IsCookStep(string step) { return false; }
    public static bool TryGetOriginalEntry(string id,out string step,out string[] ings,out string[] comps,out string plating,out bool orderable) {
        step="";ings=new string[0];comps=null;plating="";orderable=false;return false;
    }
    public static int EstimateCommon03RecipeScore(string id,string step,string[] ings) { return 100; }
    public static string[] ComputeCookingGroups(RecipeEntryDto r,List<RecipeEntryDto> all) { return new string[0]; }
    public static string[] ComputeSaladSubgroups(RecipeEntryDto r) { return new string[0]; }
}
static class LayoutEditorLevelAdminApi {
    public const string CommonW2RecipesDir="Assets/commonW2/custom_recipes",CommonW3RecipesDir="Assets/commonW3/custom_recipes",CommonW5RecipesDir="Assets/commonW5/custom_recipes",CommonW6RecipesDir="Assets/commonW6/custom_recipes";
    __ADMIN__
    internal static void Remove(string path,string id) { RemoveCustomRecipeName(path,id); }
}
static class LayoutEditorCatalogApi {
    const string CommonW2Group="w2",CommonW3Group="w3",CommonW5Group="w5",CommonW6Group="w6";
    static string FoodGroupOf(string p) {
        if(p.Contains("/commonW2/"))return p.Contains("/burger/")?"burger":CommonW2Group;
        if(p.Contains("/commonW3/"))return CommonW3Group;
        if(p.Contains("/commonW5/"))return CommonW5Group;
        if(p.Contains("/commonW6/"))return CommonW6Group;
        return "official";
    }
    static string HealGuidDesync(string p,string g) { return g; }
    static bool IsCommonW2BurgerCategory(string p) { return p.Contains("/burger/"); }
    static string RecipeTypeOf(string id) { return "composite"; }
    static string BurgerSubtypeOfPath(string p) { return ""; }
    static string[] DirectCompositionIds(CustomRecipeSO so) { return new string[0]; }
    __CATALOG__
}
static class Checks {
    static int checks;
    static void Check(bool ok,string message) { checks++;if(!ok)throw new Exception(message); }
    static string Abs(string p) { return p.StartsWith("Assets/")?Application.dataPath+p.Substring(6):p; }
    static void Put(string p,string text) {
        p=Abs(p);System.IO.Directory.CreateDirectory(Path.GetDirectoryName(p));System.IO.File.WriteAllText(p,text);
    }
    static void Asset(string p,string markers,string guid) {
        Put(p,markers);if(guid!=null)Put(p+".meta","fileFormatVersion: 2\n  guid: "+guid+"\nguid: ignored-second-guid\n");
    }
    static void Reset() { CountedFile.Reads.Clear();CountedDirectory.Scans.Clear();CountedFile.Writes=0;AssetDatabase.Refreshes=0; }
    static int Reads(string p) { int n;return CountedFile.Reads.TryGetValue(Abs(p),out n)?n:0; }
    static List<LayoutEditorLevelAdminApi.AssetRef> Legacy(string dir,string[] scripts,bool dedup) {
        var result=new List<LayoutEditorLevelAdminApi.AssetRef>();var seen=new HashSet<string>();
        foreach(var script in scripts) foreach(var file in System.IO.Directory.GetFiles(Abs(dir),"*.asset",SearchOption.AllDirectories)) {
            if(!System.IO.File.ReadAllText(file).Contains(script))continue;
            var guid=LayoutEditorLevelAdminApi.ReadAssetGuid(file+".meta");
            if(string.IsNullOrEmpty(guid)||(dedup&&!seen.Add(guid)))continue;
            result.Add(new LayoutEditorLevelAdminApi.AssetRef { guid=guid,assetPath=dir+file.Substring(Abs(dir).Length).Replace('\\','/') });
        }
        return result;
    }
    static void Equal(List<LayoutEditorLevelAdminApi.AssetRef> a,List<LayoutEditorLevelAdminApi.AssetRef> b,string label) {
        Check(a.Count==b.Count,label+" count");for(int i=0;i<a.Count;i++)Check(a[i].guid==b[i].guid&&a[i].assetPath==b[i].assetPath,label+" ordered item "+i);
    }
    static void ScanChecks() {
        var g=LayoutEditorLevelAdminApi.CustomRecipeScriptGuids;
        const string dir="Assets/scan";
        Asset(dir+"/optional-first.asset",g[1],"duplicate");
        Asset(dir+"/nested/base-wins.asset",g[0],"duplicate");
        Asset(dir+"/pizza.asset",g[2],"pizza");Asset(dir+"/sandwich.asset",g[3],"sandwich");
        Asset(dir+"/multi.asset",g[3]+"\ntext before "+g[1]+" suffix\n"+g[0],"multi");
        Asset(dir+"/original.asset",LayoutEditorLevelAdminApi.OriginalRecipeScriptGuid,"original");
        Asset(dir+"/original-duplicate.asset",LayoutEditorLevelAdminApi.OriginalRecipeScriptGuid,"duplicate");
        Asset(dir+"/upper.asset",g[0].ToUpperInvariant(),"upper");
        Asset(dir+"/missing-meta.asset",g[0],null);Asset(dir+"/empty-guid.asset",g[0],"");
        Asset(dir+"/bad-meta.asset",g[0],null);Put(dir+"/bad-meta.asset.meta","guid:without-space\n");
        Asset(dir+"/irrelevant.asset","unrelated","irrelevant");Put(dir+"/skip.prefab",g[0]);
        var expected=Legacy(dir,g,true);Reset();
        Equal(expected,LayoutEditorLevelAdminApi.ScanCustomRecipeAssets(dir),"custom legacy parity");
        Check(CountedDirectory.Scans[Abs(dir)]==1,"one directory enumeration");
        foreach(var p in System.IO.Directory.GetFiles(Abs(dir),"*.asset",SearchOption.AllDirectories))Check(Reads(p)==1,"one asset read "+p);
        Check(Reads(dir+"/multi.asset.meta")==1,"multi-script meta read once");
        var all=new List<string>(g);all.Add(LayoutEditorLevelAdminApi.OriginalRecipeScriptGuid);
        expected=Legacy(dir,all.ToArray(),true);Reset();
        Equal(expected,LayoutEditorLevelAdminApi.ScanCustomRecipeAssets(dir,true),"five-script legacy parity");
        foreach(var p in System.IO.Directory.GetFiles(Abs(dir),"*.asset",SearchOption.AllDirectories))Check(Reads(p)==1,"five types one asset read "+p);
        expected=Legacy(dir,new[] { g[0] },false);Reset();
        Equal(expected,LayoutEditorLevelAdminApi.ScanAssetsByScript(dir,g[0]),"single scanner preserves duplicate GUIDs");
        Check(LayoutEditorLevelAdminApi.ScanCustomRecipeAssets("Assets/missing").Count==0,"missing directory empty");
        const string broken="Assets/broken/read.asset";Asset(broken,g[0]+"\n"+g[1],"partial");
        CountedReader.FailAfterFirstLine=Abs(broken);
        var partial=LayoutEditorLevelAdminApi.ScanCustomRecipeAssets("Assets/broken");
        Check(partial.Count==1&&partial[0].guid=="partial","read failure retains completed matches");CountedReader.FailAfterFirstLine=null;
        System.IO.File.Delete(Abs(broken));System.IO.Directory.CreateDirectory(Abs(broken));
        Check(LayoutEditorLevelAdminApi.ScanCustomRecipeAssets("Assets/broken").Count==0,"unreadable asset tolerated");
    }
    static RecipeEntryDto Find(RecipeCatalogDto dto,string id) {
        foreach(var r in dto.recipes)if(r.id==id)return r;throw new Exception("missing recipe "+id);
    }
    static void CatalogChecks() {
        var dirs=new[] { LayoutEditorLevelAdminApi.CommonW2RecipesDir,LayoutEditorLevelAdminApi.CommonW3RecipesDir,LayoutEditorLevelAdminApi.CommonW5RecipesDir,LayoutEditorLevelAdminApi.CommonW6RecipesDir };
        foreach(var dir in dirs) {
            Put(dir+"/names.json","{\"schemaVersion\":1,\"names\":[{\"id\":\"named\",\"zh\":\"first\",\"en\":\"english\"}]}");
            for(int i=0;i<4;i++) {
                var p=dir+(i==0?"/burger":"/other")+"/dish"+i+".asset";
                Asset(p,LayoutEditorLevelAdminApi.CustomRecipeScriptGuids[i],dir+i);
                AssetDatabase.Assets[p]=new CustomRecipeSO { path=p,recipeName=i<2?"named":(i==2?"missing":null),score=20 };
            }
        }
        const string official="Assets/common01/food/Recipes/official.asset";
        Asset(official,LayoutEditorLevelAdminApi.OriginalRecipeScriptGuid,"official-guid");
        AssetDatabase.Assets[official]=new PseudoPrefabSORecipe { path=official,prefabName="official",score=40 };
        Reset();var first=LayoutEditorCatalogApi.ScanRecipes("");Check(first.recipes.Length==1+dirs.Length*4,"catalog includes original and all four custom types");
        foreach(var dir in dirs) {
            Check(Reads(dir+"/names.json")==1,"one names read per library");
            Check(CountedDirectory.Scans[Abs(dir)]==1,"catalog one scan per library");
            foreach(var r in first.recipes)if(r.assetPath.StartsWith(dir+"/",StringComparison.Ordinal)) {
                Check(r.nameZh==(r.id=="dish0"||r.id=="dish1"?"first":r.id),"name lookup and fallback");
                Check(r.nameEn==(r.id=="dish0"||r.id=="dish1"?"named":r.id=="dish2"?"missing":r.id),"recipeName english fallback unchanged");
            }
        }
        Check(Find(first,"official").guid=="official-guid","original GUID unchanged");
        Put(dirs[0]+"/names.json","{\"names\":[{\"id\":\"named\",\"zh\":\"second\"}]}");
        Put(dirs[1]+"/names.json","invalid json");System.IO.File.Delete(Abs(dirs[2]+"/names.json"));
        Reset();var second=LayoutEditorCatalogApi.ScanRecipes("");
        foreach(var r in second.recipes)if(r.id=="dish0")Check(r.nameZh==(r.assetPath.StartsWith(dirs[0]+"/",StringComparison.Ordinal)?"second":r.assetPath.StartsWith(dirs[3]+"/",StringComparison.Ordinal)?"first":"dish0"),"fresh request sees edits/malformed/missing names");
        Check(Reads(dirs[0]+"/names.json")==1&&Reads(dirs[1]+"/names.json")==1&&Reads(dirs[2]+"/names.json")==0,"failed/missing names not retried per recipe");
    }
    static void NameChecks() {
        const string p="Assets/names/names.json";Put(p,"{\"schemaVersion\":7,\"names\":[]}");Reset();
        LayoutEditorLevelAdminApi.AddCustomRecipeName(p,"b",null,null);
        Check(CountedFile.Writes==1&&AssetDatabase.Refreshes==1,"changed name written and refreshed");
        var text=System.IO.File.ReadAllText(Abs(p));var old=new DateTime(2001,1,1);System.IO.File.SetLastWriteTimeUtc(Abs(p),old);Reset();
        LayoutEditorLevelAdminApi.AddCustomRecipeName(p,"b",null,null);
        Check(CountedFile.Writes==0&&AssetDatabase.Refreshes==0&&System.IO.File.GetLastWriteTimeUtc(Abs(p))==old,"identical names skips write/Refresh and preserves timestamp");
        Check(System.IO.File.ReadAllText(Abs(p))==text,"unchanged names bytes preserved");
        LayoutEditorLevelAdminApi.Remove(p,"absent");Check(CountedFile.Writes==0&&AssetDatabase.Refreshes==0,"missing name removal no-op");
        LayoutEditorLevelAdminApi.AddCustomRecipeName(p,"a","new","english");
        Check(CountedFile.Writes==1&&AssetDatabase.Refreshes==1,"new row writes");
        text=System.IO.File.ReadAllText(Abs(p));Check(text.IndexOf("\"a\"",StringComparison.Ordinal)<text.IndexOf("\"b\"",StringComparison.Ordinal)&&text.Contains("7"),"ordinal order and schema preserved");
        Put(p,"{\"schemaVersion\":1,\"names\":[{\"id\":\"b\",\"zh\":\"old\"},{\"id\":\"b\",\"zh\":\"last\"}]}");Reset();
        LayoutEditorLevelAdminApi.AddCustomRecipeName(p,"b","last","b");
        Check(CountedFile.Writes==1,"duplicate name rows still normalized");Reset();
        LayoutEditorLevelAdminApi.Remove(p,"b");Check(CountedFile.Writes==1&&AssetDatabase.Refreshes==1,"existing row removed and refreshed");
        Put(p,"invalid json");Reset();LayoutEditorLevelAdminApi.AddCustomRecipeName(p,"repair","ok",null);
        Check(CountedFile.Writes==1&&AssetDatabase.Refreshes==1,"malformed names still repaired");
        Put(p,"invalid json");Reset();LayoutEditorLevelAdminApi.Remove(p,"repair");Check(CountedFile.Writes==0,"malformed removal tolerated");
    }
    static int Main(string[] args) {
        Application.dataPath=Path.Combine(args[0],"Assets");ScanChecks();CatalogChecks();NameChecks();
        Console.WriteLine("PASS: "+checks+" production recipe IO checks; actual temporary files, counted scans/reads/writes/Refresh.");return 0;
    }
}
'''


def main():
    admin = (EDITOR / "LayoutEditorLevelAdminApi.cs").read_text(encoding="utf-8")
    catalog = (EDITOR / "LayoutEditorCatalogApi.cs").read_text(encoding="utf-8")
    declarations = [r"public class AssetRef\b", r"public static string\[\] CustomRecipeScriptGuids\b"]
    declarations += [r"(?:public|private|internal) static [^\n]+\b" + name + r"\(" for name in (
        "AbsPath", "AssetFolderExists", "ReadAssetGuid", "ScanAssetsByScripts", "ScanAssetsByScript",
        "LoadCustomRecipeZhMap", "LoadCustomRecipeNamesFromDir", "AddCustomRecipeName", "RemoveCustomRecipeName")]
    declarations += [r"public static List<AssetRef> ScanCustomRecipeAssets\(string dirAssetPath\)",
                     r"internal static List<AssetRef> ScanCustomRecipeAssets\(string dirAssetPath, bool includeOriginal\)",
                     r"private struct NameRow\b", r"private class CustomNamesDoc\b", r"private class CustomNamesEntry\b"]
    members = [extract(admin, d) for d in declarations]
    members += re.findall(r"    public const string (?:CustomRecipeScriptGuid|OptionalBurgerScriptGuid|OptionalPizzaScriptGuid|OptionalSandwichScriptGuid|PseudoPrefabScriptGuid|OriginalRecipeScriptGuid) = [^;]+;", admin)
    program = HARNESS.replace("__ADMIN__", "\n".join(members)).replace("__CATALOG__", "\n".join(
        extract(catalog, r"(?:public|internal) static [^\n]+\b" + name + r"\(") for name in ("ScanRecipes", "IsInternalRecipe")))
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1")
    with tempfile.TemporaryDirectory(prefix="recipe-scan-io-") as temp:
        directory = Path(temp)
        (directory / "Program.cs").write_text(program, encoding="utf-8")
        for framework in ("net35", "net8.0"):
            package = ('<ItemGroup><PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net35" '
                       'Version="1.0.3" /></ItemGroup>') if framework == "net35" else ""
            project = directory / "Checks.csproj"
            project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                               '<TargetFramework>' + framework + '</TargetFramework><LangVersion>4</LangVersion>'
                               '<GenerateAssemblyInfo>false</GenerateAssemblyInfo><EnableNETAnalyzers>false</EnableNETAnalyzers>'
                               '<AutomaticallyUseReferenceAssemblyPackages>false</AutomaticallyUseReferenceAssemblyPackages>'
                               '<NoWarn>0649</NoWarn><NuGetAudit>false</NuGetAudit></PropertyGroup>' + package + '</Project>', encoding="utf-8")
            command = ["dotnet", "build", str(project), "--verbosity", "quiet"] if framework == "net35" else [
                "dotnet", "run", "--project", str(project), "--", str(directory)]
            subprocess.run(command, env=env, timeout=120, check=True)
            print("PASS: " + framework + " C#4 " + ("compile" if framework == "net35" else "execution"), flush=True)


if __name__ == "__main__":
    main()
