using System;
using System.Reflection;
using LevelEditor;

// Older hosts own the singleton and bundle cache on PseudoPrefabManager itself.
// Newer hosts share both with the world map. Only a level manager has a level stub.
internal static class LayoutEditorManagerCompat
{
    internal static PseudoPrefabManager Current
    {
        get { return PseudoPrefabManager.Instance as PseudoPrefabManager; }
    }

    internal static bool OtherManagerActive
    {
        get { return PseudoPrefabManager.Instance != null && Current == null; }
    }

    internal static readonly FieldInfo BundleField = FindField("bundleDict");
    internal static readonly FieldInfo ManifestField = FindField("assetBundleManifest");
    internal static readonly FieldInfo InitializingField = FindField("initializing");
    internal static readonly MethodInfo EnsureBundles = FindMethod("EnsureLoadAllAssetBundles", Type.EmptyTypes);
    internal static readonly MethodInfo LoadBundle = FindMethod("LoadAssetBundle", typeof(string), typeof(bool));

    // FlattenHierarchy does not include private instance members. Harmony also
    // needs the actual declaring method when the bundle loader is inherited.
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.DeclaredOnly
        | BindingFlags.Public | BindingFlags.NonPublic;

    private static FieldInfo FindField(string name)
    {
        for (var type = typeof(PseudoPrefabManager); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, Declared);
            if (field != null) return field;
        }
        return null;
    }

    private static MethodInfo FindMethod(string name, params Type[] signature)
    {
        for (var type = typeof(PseudoPrefabManager); type != null; type = type.BaseType)
        {
            var method = type.GetMethod(name, Declared, null, signature, null);
            if (method != null) return method;
        }
        return null;
    }
}
