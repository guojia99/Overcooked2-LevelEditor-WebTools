using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using LevelEditorStub;
using UnityEditor;
using UnityEngine;

/// <summary>Native per-set layout: one info bundle and one bundle per scene.</summary>
public static class LayoutEditorSetBundleOwnership
{
    private const string LegacyBundlePattern = @"(?:[^\s""']*/)?custom_(?:recipes|content)";

    private sealed class LegacyReferenceRepair
    {
        public string path, bundleName, assetPath, targetPath, oldAssetPath;
        public long localId, targetLocalId, oldAssetLocalId;
        public PseudoPrefabSO wrapper;
        public UnityEngine.Object target;
    }

    public static void Normalize(string setName)
    {
        if (string.IsNullOrEmpty(setName) || !Regex.IsMatch(setName, @"^[a-z0-9_]+$"))
            throw new InvalidOperationException("Invalid level set name: " + setName);
        var root = "Assets/LevelSets/" + setName;
        if (!AssetDatabase.IsValidFolder(root))
            throw new InvalidOperationException("Missing level set: " + root);
        var paths = new List<string>();
        paths.Add(root);
        foreach (var path in AssetDatabase.GetAllAssetPaths())
            if (path.StartsWith(root + "/", StringComparison.Ordinal))
                paths.Add(path);

        var sceneNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        sceneNames.Add("info_" + setName);
        foreach (var path in paths)
            if (!AssetDatabase.IsValidFolder(path) && path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            {
                if (!path.StartsWith(root + "/scenes/", StringComparison.Ordinal))
                    throw new InvalidOperationException("Move scene into the set scenes directory: " + path);
                if (!sceneNames.Add(Path.GetFileNameWithoutExtension(path)))
                    throw new InvalidOperationException("Duplicate scene bundle name: " + path);
            }
        var references = new HashSet<string>(paths, StringComparer.Ordinal);
        foreach (var path in AssetDatabase.GetDependencies(paths.ToArray(), true)) references.Add(path);
        // Resolve every known wrapper first, including unsaved in-memory fields. Do
        // not clear a string unless its persistent replacement is unambiguous.
        var repairs = CollectLegacyReferenceRepairs(root, references);
        foreach (var path in references)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".asset" && ext != ".prefab" && ext != ".unity") continue;
            if (!File.Exists(path))
                throw new IOException("Cannot inspect bundle reference: " + path);
            var match = Regex.Match(ReadBundleReferenceText(path, repairs),
                @"(?mi)^\s*(?:-\s+)?(?:bundleName|m_bundleName):\s*[""']?((?:[^\s""']*/)?custom_(?:recipes|content))[""']?\s*$");
            if (match.Success)
                throw new InvalidOperationException("Legacy custom bundle string requires direct asset reference repair: "
                    + match.Groups[1].Value + " <- " + path);
        }
        var oldNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            var importer = AssetImporter.GetAtPath(path);
            if (importer == null) continue;
            var expected = "";
            if (path == root)
                expected = setName + "/info_" + setName;
            else if (!AssetDatabase.IsValidFolder(path) && path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
            {
                expected = setName + "/" + Path.GetFileNameWithoutExtension(path);
            }
            if (importer.assetBundleName == expected && string.IsNullOrEmpty(importer.assetBundleVariant)) continue;
            if (!string.IsNullOrEmpty(importer.assetBundleName))
                oldNames.Add(importer.assetBundleName + (string.IsNullOrEmpty(importer.assetBundleVariant)
                    ? "" : "." + importer.assetBundleVariant));
            importer.SetAssetBundleNameAndVariant(expected, "");
            importer.SaveAndReimport();
        }
        foreach (var name in oldNames)
            if ((AssetDatabase.GetAssetPathsFromAssetBundle(name) ?? new string[0]).Length == 0)
                AssetDatabase.RemoveAssetBundleName(name, false);
        // Reimporting labels can reload SOs. Reacquire and validate the complete
        // plan before changing fields; the export SaveAssets barrier owns saving.
        foreach (var repair in repairs)
        {
            repair.wrapper = FindWrapper(repair.path, repair.localId);
            if (repair.wrapper == null || repair.wrapper.bundleName != repair.bundleName
                || repair.wrapper.assetPath != repair.assetPath
                || (repair.wrapper.asset == null ? repair.oldAssetPath != null
                    : AssetDatabase.GetAssetPath(repair.wrapper.asset) != repair.oldAssetPath
                        || LocalId(repair.wrapper.asset) != repair.oldAssetLocalId))
                throw new InvalidOperationException("Custom bundle reference changed during preflight: " + repair.path);
            repair.target = FindAsset(repair.targetPath, repair.targetLocalId);
            if (!IsPersistentTarget(repair.target, repair.wrapper))
                throw new InvalidOperationException("Custom bundle direct asset disappeared during preflight: " + repair.path);
        }
        foreach (var repair in repairs)
        {
            Undo.RecordObject(repair.wrapper, "Repair legacy custom bundle reference");
            repair.wrapper.asset = repair.target;
            repair.wrapper.bundleName = "";
            repair.wrapper.assetPath = "";
            EditorUtility.SetDirty(repair.wrapper);
            Debug.Log("[SetExporter] 已修复旧自定义包引用: " + repair.path + " -> "
                + AssetDatabase.GetAssetPath(repair.target));
        }
    }

    private static bool IsLegacyBundle(string name)
    {
        return !string.IsNullOrEmpty(name)
            && Regex.IsMatch(name, "^" + LegacyBundlePattern + "$", RegexOptions.IgnoreCase);
    }

    private static bool IsPersistentTarget(UnityEngine.Object target, PseudoPrefabSO wrapper)
    {
        if (target == null || target == wrapper) return false;
        var path = AssetDatabase.GetAssetPath(target);
        return !string.IsNullOrEmpty(path) && !AssetDatabase.IsValidFolder(path);
    }

    private static long LocalId(UnityEngine.Object asset)
    {
        return Unsupported.GetLocalIdentifierInFile(asset.GetInstanceID());
    }

    private static PseudoPrefabSO FindWrapper(string path, long localId)
    {
        return FindAsset(path, localId) as PseudoPrefabSO;
    }

    private static UnityEngine.Object FindAsset(string path, long localId)
    {
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset != null && LocalId(asset) == localId) return asset;
        }
        return null;
    }

    private static List<LegacyReferenceRepair> CollectLegacyReferenceRepairs(string root, HashSet<string> references)
    {
        var repairs = new List<LegacyReferenceRepair>();
        foreach (var path in references)
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".asset" && extension != ".prefab") continue;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var wrapper = asset as PseudoPrefabSO;
                if (wrapper == null || !IsLegacyBundle(wrapper.bundleName)) continue;
                if (!path.StartsWith(root + "/", StringComparison.Ordinal))
                    throw new InvalidOperationException("Legacy custom bundle reference is outside the target set: " + path);
                var target = wrapper.asset;
                if (target != null)
                {
                    if (!IsPersistentTarget(target, wrapper))
                        throw new InvalidOperationException("Legacy custom bundle direct asset is not persistent: " + path);
                    if (!string.IsNullOrEmpty(wrapper.assetPath)
                        && !string.Equals(wrapper.assetPath.Trim('"').Replace('\\', '/'), AssetDatabase.GetAssetPath(target),
                            StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Legacy custom bundle direct asset conflicts with its asset path: " + path);
                }
                else
                {
                    var targetPath = (wrapper.assetPath ?? "").Trim('"').Replace('\\', '/');
                    if (!targetPath.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Legacy custom bundle needs an exact asset path inside the target set: " + path);
                    target = AssetDatabase.LoadMainAssetAtPath(targetPath);
                    // A prefab's embedded hierarchy still resolves to its main
                    // GameObject. Sprite/mesh/model and other subassets need a
                    // caller type that a generic PseudoPrefabSO does not encode.
                    var mainAsset = target;
                    foreach (var candidate in AssetDatabase.LoadAllAssetsAtPath(targetPath))
                    {
                        if (candidate == null || candidate == mainAsset) continue;
                        if (mainAsset is GameObject && targetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                            && (candidate is GameObject || candidate is Component)) continue;
                        if (target != null)
                            throw new InvalidOperationException("Legacy custom bundle asset path is ambiguous: " + targetPath + " <- " + path);
                        target = candidate;
                    }
                    if (!IsPersistentTarget(target, wrapper)
                        || !AssetDatabase.GetAssetPath(target).StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Legacy custom bundle asset is missing: " + targetPath + " <- " + path);
                }
                var localId = LocalId(wrapper);
                if (localId == 0)
                    throw new InvalidOperationException("Cannot identify legacy custom bundle SO: " + path);
                var targetLocalId = LocalId(target);
                if (targetLocalId == 0)
                    throw new InvalidOperationException("Cannot identify legacy custom bundle direct asset: " + path);
                repairs.Add(new LegacyReferenceRepair { path = path, localId = localId, wrapper = wrapper,
                    bundleName = wrapper.bundleName, assetPath = wrapper.assetPath,
                    oldAssetPath = wrapper.asset != null ? AssetDatabase.GetAssetPath(wrapper.asset) : null,
                    oldAssetLocalId = wrapper.asset != null ? LocalId(wrapper.asset) : 0,
                    targetPath = AssetDatabase.GetAssetPath(target), targetLocalId = targetLocalId, target = target });
            }
        }
        return repairs;
    }

    /// <summary>Validate pending SO repairs without globally saving unrelated dirty assets.</summary>
    public static string ReadValidatedBundleReferenceText(string path)
    {
        return ReadBundleReferenceText(path, null);
    }

    private static string ReadBundleReferenceText(string path, List<LegacyReferenceRepair> repairs)
    {
        var text = File.ReadAllText(path);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension != ".asset" && extension != ".prefab") return text;
        var safeIds = new HashSet<long>();
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            var wrapper = asset as PseudoPrefabSO;
            if (wrapper != null && string.IsNullOrEmpty(wrapper.bundleName) && IsPersistentTarget(wrapper.asset, wrapper))
                safeIds.Add(LocalId(wrapper));
        }
        if (repairs != null)
            foreach (var repair in repairs)
                if (repair.path == path) safeIds.Add(repair.localId);
        // Only a root bundleName field in the exact known Unity YAML document
        // can be stale after a pending repair. Unknown/nested/alias fields remain.
        var documents = Regex.Matches(text, @"(?m)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?$");
        for (int i = documents.Count - 1; i >= 0; i--)
        {
            long localId;
            if (!long.TryParse(documents[i].Groups[1].Value, out localId) || localId == 0 || !safeIds.Contains(localId)) continue;
            var start = documents[i].Index;
            var end = i + 1 < documents.Count ? documents[i + 1].Index : text.Length;
            var block = text.Substring(start, end - start);
            var field = new Regex(@"(?m)^  bundleName:[ \t]*[""']?((?i:" + LegacyBundlePattern
                + @"))[""']?[ \t]*\r?$");
            if (field.Matches(block).Count != 1) continue;
            block = field.Replace(block, "  bundleName: ", 1);
            text = text.Substring(0, start) + block + text.Substring(end);
        }
        return text;
    }
}
