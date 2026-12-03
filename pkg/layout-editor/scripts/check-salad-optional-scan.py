#!/usr/bin/env python3
"""Compile extracted production SyncOptionals as C#4/net35; run counted stubs on net8."""
import os
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Assets/Editor/LayoutEditor/LayoutEditorSaladSauceFactory.cs"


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
namespace UnityEngine {
    public class Object { public string name; }
    public class ScriptableObject : Object { }
}
class PseudoPrefabSO : ScriptableObject { }
class CustomRecipeSO : ScriptableObject {
    public string recipeName;
    public int score;
    public PseudoPrefabSO modelSO;
}
class LevelInfoSO {
    public ScriptableObject[] recipes, optionalRecipeMatchListItems;
}
namespace UnityEditor {
    static class AssetDatabase {
        internal static Dictionary<string,ScriptableObject> Assets = new Dictionary<string,ScriptableObject>();
        internal static string[] Paths;
        internal static int Queries, GuidLookups, Loads;
        public static string[] FindAssets(string filter, string[] folders) {
            Queries++;
            if (filter != "t:CustomRecipeSO" || folders.Length != 1
                || folders[0] != "Assets/commonW3/custom_recipes/salad")
                throw new Exception("unexpected asset query");
            string[] guids = new string[Paths.Length];
            for (int i = 0; i < guids.Length; i++) guids[i] = i.ToString();
            return guids;
        }
        public static string GUIDToAssetPath(string guid) {
            GuidLookups++;
            return Paths[int.Parse(guid)];
        }
        public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object {
            Loads++;
            if (!Assets.ContainsKey(path)) throw new Exception("unexpected load: " + path);
            return Assets[path] as T;
        }
        internal static void Reset() { Queries = 0; GuidLookups = 0; Loads = 0; }
    }
}
static class LayoutEditorSaladSauceFactory {
    __PRODUCTION__
}
static class Checks {
    const string Prefix = "Web_SauceSalad_";
    const string Salad = "Assets/commonW3/custom_recipes/salad/";
    static int checks, cases;
    static ScriptableObject other = new ScriptableObject { name = "OtherOptional" };
    static ScriptableObject near = new ScriptableObject { name = Prefix + "OptionalKeep" };
    static string[] storyAnchors = { Salad + Prefix + "Optional_Story_A.asset", Salad + Prefix + "Optional_Story_B.asset" };
    static string[] dlcAnchors = { Salad + Prefix + "Optional_DLC11_A.asset", Salad + Prefix + "Optional_DLC11_B.asset" };
    static string[] sauces = {
        "Assets/commonW1/pseudo_prefab_so/dlc11/food/dlc11_ketchup.asset",
        "Assets/commonW1/pseudo_prefab_so/dlc11/food/dlc11_mustard.asset"
    };
    static string[] storyNodes = {
        "Assets/common01/food/Ingredients/LettuceSO.asset",
        "Assets/common01/food/Ingredients/TomatoSO.asset",
        "Assets/common01/food/Ingredients/CucumberSO.asset"
    };
    static string[] dlcNodes = {
        "Assets/common03/food/Ingredients/dlc11/dlc11_lettuce.asset",
        "Assets/common03/food/Ingredients/dlc11/dlc11_tomato.asset",
        "Assets/common03/food/Ingredients/dlc11/dlc11_cucumber.asset",
        "Assets/common03/food/Ingredients/dlc11/dlc11_corn.asset",
        "Assets/common03/food/Ingredients/dlc11/dlc11_onion_salad.asset"
    };
    static void Check(bool ok, string label) { checks++; if (!ok) throw new Exception(label); }
    static CustomRecipeSO Recipe(string name, int score, string model) {
        return new CustomRecipeSO { recipeName = name, score = score,
            modelSO = model == null ? null : new PseudoPrefabSO { name = model } };
    }
    static ScriptableObject[] OldOptionals() {
        return new ScriptableObject[] {
            new CustomRecipeSO { name = Prefix + "Optional_Story_Stale" }, other, null,
            new CustomRecipeSO { name = Prefix + "Optional_DLC11_Stale" }, near
        };
    }
    static void Equal(ScriptableObject[] actual, List<ScriptableObject> expected, string label) {
        Check(actual != null && actual.Length == expected.Count, label + " count");
        for (int i = 0; i < expected.Count; i++)
            Check(object.ReferenceEquals(actual[i], expected[i]), label + " ordered item " + i);
    }
    static void Add(List<ScriptableObject> expected, string[] paths) {
        foreach (string path in paths) expected.Add(AssetDatabase.Assets[path]);
    }
    static void NoSalad(string label, ScriptableObject[] recipes) {
        LevelInfoSO info = new LevelInfoSO { recipes = recipes, optionalRecipeMatchListItems = OldOptionals() };
        AssetDatabase.Reset();
        LayoutEditorSaladSauceFactory.SyncOptionals(info);
        Check(AssetDatabase.Queries == 0 && AssetDatabase.GuidLookups == 0 && AssetDatabase.Loads == 0,
            label + " zero asset IO");
        Equal(info.optionalRecipeMatchListItems, new List<ScriptableObject> { other, null, near }, label + " cleanup");
        Check(object.ReferenceEquals(info.recipes, recipes), label + " recipes unchanged");
        cases++;
    }
    static void Family(string label, bool story, bool dlc, bool nullModel) {
        List<ScriptableObject> recipes = new List<ScriptableObject>();
        if (story) recipes.Add(Recipe(Prefix + "FinalStory", 100, "SaladStoryModel"));
        if (dlc) recipes.Add(Recipe(Prefix + "FinalDLC", 100, nullModel ? null : "SaladDLC11Model"));
        // Inactive recipes from either family must never enable the other family.
        recipes.Add(Recipe(Prefix + "InactiveStory", 0, "Story"));
        recipes.Add(Recipe(Prefix + "InactiveDLC", -1, "DLC11"));
        List<ScriptableObject> old = new List<ScriptableObject>(OldOptionals());
        old.Add(AssetDatabase.Assets[sauces[0]]);
        LevelInfoSO info = new LevelInfoSO { recipes = recipes.ToArray(), optionalRecipeMatchListItems = old.ToArray() };
        List<ScriptableObject> expected = new List<ScriptableObject> { other, null, near, AssetDatabase.Assets[sauces[0]] };
        if (story) Add(expected, storyAnchors);
        if (dlc) Add(expected, dlcAnchors);
        expected.Add(AssetDatabase.Assets[sauces[1]]);
        if (story) Add(expected, storyNodes);
        if (dlc) Add(expected, dlcNodes);
        AssetDatabase.Reset();
        LayoutEditorSaladSauceFactory.SyncOptionals(info);
        Check(AssetDatabase.Queries == 1, label + " one query");
        Check(AssetDatabase.GuidLookups == AssetDatabase.Paths.Length, label + " all GUIDs visited");
        Check(AssetDatabase.Loads == 2 + (story ? 5 : 0) + (dlc ? 7 : 0), label + " only matching anchors and required nodes loaded");
        Equal(info.optionalRecipeMatchListItems, expected, label + " anchors/nodes, cleanup and dedup");
        cases++;
    }
    static int Main() {
        List<string> paths = new List<string>();
        paths.AddRange(storyAnchors); paths.AddRange(dlcAnchors);
        paths.Add(Salad + Prefix + "Optional_Other_A.asset");
        paths.Add(Salad + Prefix + "FinalStory.asset");
        paths.Add(Salad + "Unrelated.asset");
        foreach (string path in paths)
            AssetDatabase.Assets.Add(path, new CustomRecipeSO { name = Path.GetFileNameWithoutExtension(path) });
        AssetDatabase.Paths = paths.ToArray();
        foreach (string[] group in new string[][] { sauces, storyNodes, dlcNodes })
            foreach (string path in group)
                AssetDatabase.Assets.Add(path, new PseudoPrefabSO { name = Path.GetFileNameWithoutExtension(path) });
        NoSalad("null recipes", null);
        NoSalad("empty recipes", new ScriptableObject[0]);
        NoSalad("unrelated and inactive recipes", new ScriptableObject[] {
            null, other, Recipe("OrdinarySalad", 100, "Story"), Recipe(null, 100, "Story"),
            Recipe(Prefix + "InactiveStory", 0, "Story"), Recipe(Prefix + "InactiveDLC", -1, "DLC11")
        });
        Family("Story", true, false, false);
        Family("DLC", false, true, false);
        Family("both", true, true, false);
        Family("DLC null model", false, true, true);
        AssetDatabase.Reset();
        LayoutEditorSaladSauceFactory.SyncOptionals(null);
        Check(AssetDatabase.Queries == 0 && AssetDatabase.GuidLookups == 0 && AssetDatabase.Loads == 0, "null info zero IO");
        cases++;
        LevelInfoSO empty = new LevelInfoSO();
        LayoutEditorSaladSauceFactory.SyncOptionals(empty);
        Equal(empty.optionalRecipeMatchListItems, new List<ScriptableObject>(), "empty info assigns empty array");
        Check(AssetDatabase.Queries == 0 && AssetDatabase.Loads == 0, "empty info zero IO");
        cases++;
        Console.WriteLine("PASS: " + cases + " cases, " + checks + " production SyncOptionals checks; counted AssetDatabase IO.");
        return 0;
    }
}
'''


def main():
    source = SOURCE.read_text(encoding="utf-8")
    members = []
    for name in ("Root", "Prefix"):
        matches = re.findall(r'    const string ' + name + r' = "[^"\n]*";', source)
        assert len(matches) == 1, name
        members += matches
    members += [extract(source, r"public static void SyncOptionals\(LevelInfoSO info\)"),
                extract(source, r"static T Required<T>\(string p\)")]
    program = HARNESS.replace("__PRODUCTION__", "\n".join(members))
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1")
    with tempfile.TemporaryDirectory(prefix="salad-optional-scan-") as temp:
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
                "dotnet", "run", "--project", str(project)]
            subprocess.run(command, env=env, timeout=120, check=True)
            print("PASS: " + framework + " C#4 " + ("compile" if framework == "net35" else "execution"), flush=True)


if __name__ == "__main__":
    main()
