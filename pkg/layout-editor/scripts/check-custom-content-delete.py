#!/usr/bin/env python3
"""Run production custom-content deletion/listing against Unity API doubles.

C# 4 compilation and execution cover metadata matching, missing assets, duplicate
records, failed directory deletion and replay after Config persistence failure.
Generated projects and fake assets stay in a temporary directory.
"""
import os
from pathlib import Path
import re
import subprocess
import tempfile


ROOT = Path(__file__).resolve().parents[2]


def extract(source, name):
    match = re.search(r'    (?:public|private) static [^\n]+\b' + name + r'\(', source)
    assert match, name
    start = source.index('{', match.start())
    depth = 0
    tokens = r'@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|//[^\n]*|/\*[\s\S]*?\*/|[{}]'
    for token in re.finditer(tokens, source[start:]):
        if token.group() == '{':
            depth += 1
        elif token.group() == '}':
            depth -= 1
            if depth == 0:
                return source[match.start():start + token.end()]
    raise AssertionError(name)


HARNESS = r'''
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
namespace UnityEngine {
    public class Object { }
    public class ScriptableObject : Object { }
    public class GameObject : Object { }
}
namespace UnityEditor {
    static class EditorUtility {
        public static void SetDirty(UnityEngine.Object value) { State.events.Add("dirty"); }
    }
    static class AssetDatabase {
        public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object {
            if (typeof(T) == typeof(CustomContentConfigSO)) return State.config as T;
            UnityEngine.Object value;
            return path != null && State.assets.TryGetValue(path, out value) ? value as T : null;
        }
        public static bool IsValidFolder(string path) { return State.folders.Contains(path); }
        public static bool DeleteAsset(string path) {
            State.events.Add("delete");
            if (State.deleteFails) return false;
            State.folders.Remove(path);
            var paths = new List<string>(State.assets.Keys);
            foreach (var asset in paths)
                if (asset.StartsWith(path + "/", StringComparison.Ordinal)) State.assets.Remove(asset);
            return true;
        }
        public static string AssetPathToGUID(string path) { return "guid:" + path; }
        public static void SaveAssets() {
            State.events.Add("save");
            if (State.saveFails) throw new IOException("injected save failure");
            State.persistedEntries = State.config.entries;
        }
        public static void Refresh() { State.events.Add("refresh"); }
    }
}
class CustomContentConfigSO : ScriptableObject {
    public class Entry {
        public string id, kind, nameZh, nameEn, templateId, prefabPath, nodePath, iconPath, updatedAt;
    }
    public Entry[] entries;
}
class CustomContentItemDto {
    public string id, kind, nameZh, nameEn, templateId, assetPath, guid, nodePath, iconUrl, updatedAt, bundleName;
    public string[] warnings;
}
class CustomContentListDto {
    public string setName;
    public CustomContentItemDto[] items;
}
static class LayoutEditorLevelAdminApi {
    public static void InvalidatePseudoPrefabSearchFolders() { State.events.Add("invalidate"); }
}
static class State {
    public static CustomContentConfigSO config;
    public static CustomContentConfigSO.Entry[] persistedEntries;
    public static HashSet<string> folders = new HashSet<string>();
    public static Dictionary<string, UnityEngine.Object> assets = new Dictionary<string, UnityEngine.Object>();
    public static List<string> events = new List<string>();
    public static bool deleteFails, saveFails;
}
static class Api {
    const string LevelSetsRoot = "Assets/LevelSets", ContentDir = "custom_content", ConfigName = "Config.asset";
    static string AbsPath(string path) { return path; }
    static UnityEngine.Object FindStandaloneSo(string path) { return new ScriptableObject(); }
    static void FillItemSettings(CustomContentItemDto dto, CustomContentConfigSO.Entry entry) {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(entry.prefabPath) == null)
            throw new Exception("missing prefab must remain available for deletion");
    }
__METHODS__
}
static class Checks {
    const string ItemDir = "Assets/LevelSets/test/custom_content/ingredient/apple";
    static int count;
    static CustomContentConfigSO.Entry Entry(string id, string kind, string path) {
        return new CustomContentConfigSO.Entry { id = id, kind = kind, prefabPath = path };
    }
    static void Check(bool ok, string message) {
        count++;
        if (!ok) throw new Exception(message);
    }
    static void Reset(params CustomContentConfigSO.Entry[] entries) {
        State.config = new CustomContentConfigSO { entries = entries };
        State.persistedEntries = entries;
        State.folders.Clear(); State.assets.Clear(); State.events.Clear();
        State.deleteFails = State.saveFails = false;
    }
    static string Delete() { return Api.Delete("test", "ingredient", "apple"); }
    static void Main() {
        Reset(Entry("apple", "ingredient", ItemDir + "/apple.prefab"));
        State.folders.Add(ItemDir);
        Check(Delete() == null, "normal delete succeeds");
        Check(!State.folders.Contains(ItemDir) && State.persistedEntries.Length == 0, "assets and Config removed");
        Check(State.events.IndexOf("delete") < State.events.IndexOf("dirty")
            && State.events.IndexOf("dirty") < State.events.IndexOf("save"), "asset deletion precedes saved Config removal");
        Check(Delete() == null && State.persistedEntries.Length == 0, "successful delete can be replayed");

        var sibling = Entry("apples", "ingredient", ItemDir + "s/apples.prefab");
        var otherKind = Entry("apple", "utensil", "Assets/LevelSets/test/custom_content/utensil/apple/apple.prefab");
        Reset(Entry("apple", "ingredient", ItemDir + "/renamed.prefab"),
            Entry("apple", "ingredient", ""), Entry("old_id", "old_kind", ItemDir.Replace('/', '\\') + "\\old.prefab"),
            sibling, otherKind, null);
        State.folders.Add(ItemDir);
        Check(Delete() == null, "historical filenames and duplicate entries delete");
        Check(State.config.entries.Length == 3 && ReferenceEquals(State.config.entries[0], sibling)
            && ReferenceEquals(State.config.entries[1], otherKind), "only matching identity/directory records removed");

        Reset(Entry("apple", "ingredient", ItemDir + "/apple.prefab"));
        Check(Delete() == null && State.config.entries.Length == 0, "missing folder still cleans Config");
        Reset(Entry("apple", "ingredient", ItemDir + "/apple.prefab"));
        State.folders.Add(ItemDir); State.deleteFails = true;
        Check(Delete() != null && State.config.entries.Length == 1, "directory deletion failure preserves Config");
        Check(!State.events.Contains("save") && !State.events.Contains("dirty"), "failed directory deletion never persists metadata removal");

        Reset(Entry("apple", "ingredient", ItemDir + "/apple.prefab"));
        State.folders.Add(ItemDir); State.saveFails = true;
        try { Delete(); throw new Exception("save failure was hidden"); }
        catch (IOException) { }
        Check(!State.folders.Contains(ItemDir) && State.persistedEntries.Length == 1, "save failure retains recoverable stale Config on disk");
        State.config.entries = State.persistedEntries;
        State.saveFails = false;
        Check(Delete() == null && State.persistedEntries.Length == 0, "retry after domain reload completes Config persistence");

        Reset(Entry("apple", "ingredient", ItemDir + "/missing.prefab"),
            Entry("empty", "ingredient", null), sibling, otherKind);
        State.assets[sibling.prefabPath] = new GameObject();
        State.config.entries[1].iconPath = "missing_icon.png";
        var list = Api.List("test", "ingredient").items;
        Check(list.Length == 3, "list includes missing prefab and missing path entries");
        Check(Array.Exists(list[0].warnings, delegate(string s) { return s.Contains("Prefab"); })
            && list[1].assetPath == "" && list[1].guid == "", "missing entries have warnings and safe empty fields");
        Check(list[2].id == "apples", "existing ingredient remains readable");
        Check(Api.Delete("../test", "ingredient", "apple") != null
            && Api.Delete("test", "ingredient", "ap-ple") != null, "invalid identity cannot target a sanitized neighbor");
        Console.WriteLine("PASS " + count + " custom-content deletion/listing assertions; production methods with Unity API doubles.");
    }
}
'''


def main():
    source = (ROOT / 'Assets/Editor/LayoutEditor/LayoutEditorCustomContentApi.cs').read_text(encoding='utf-8-sig')
    methods = '\n'.join(extract(source, name) for name in ('Delete', 'List', 'LoadConfig', 'Root', 'Sanitize'))
    with tempfile.TemporaryDirectory(prefix='oc2-content-delete-') as temp:
        out = Path(temp)
        (out / 'Program.cs').write_text(HARNESS.replace('__METHODS__', methods))
        (out / 'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
        (out / 'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
            '<TargetFramework>net8.0</TargetFramework><LangVersion>4</LangVersion><GenerateAssemblyInfo>false</GenerateAssemblyInfo>'
            '<NuGetAudit>false</NuGetAudit><WarningLevel>0</WarningLevel></PropertyGroup></Project>')
        subprocess.run(['dotnet', 'run', '--project', str(out / 'Checks.csproj')], cwd=out,
            env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1'), check=True, timeout=120)


if __name__ == '__main__':
    main()
