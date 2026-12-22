using System;
using System.IO;
using System.Reflection;
using LevelEditor;
using LevelEditorStub;

// The old host reads a serialized template from each scene. The new host
// selects a template inside LevelConfigSetup, even for scenes with stale YAML.
internal static class LayoutEditorConfigCompat
{
    private static readonly FieldInfo TemplateField = typeof(PseudoPrefabManagerStub).GetField("configTemplateSO");
    internal static bool UsesSceneTemplate { get { return TemplateField != null; } }

    internal static PseudoPrefabSO GetSceneTemplate(PseudoPrefabManagerStub manager)
    {
        return UsesSceneTemplate ? (PseudoPrefabSO)TemplateField.GetValue(manager) : null;
    }

    internal static void SetSceneTemplate(PseudoPrefabManagerStub manager, PseudoPrefabSO template)
    {
        if (UsesSceneTemplate) TemplateField.SetValue(manager, template);
    }

    // Match the two built-in templates used by SetupConfig(LevelInfoSO, int).
    internal static string BuiltInBundle(LevelInfoSO info)
    {
        if (UsesSceneTemplate) return null;
        return info.levelType == LevelInfoSO.LevelType.Horde ? "bundle293" : "bundle47";
    }

    internal static void ValidateBuiltInBundle(LevelInfoSO info)
    {
        string bundle = BuiltInBundle(info);
        if (bundle != null && !LayoutEditorCatalogApi.BundleFileExists(bundle))
            throw new InvalidDataException("缺少宿主关卡配置模板所需的资源包：" + bundle);
    }

    internal static LevelConfigBase SetupConfig(PseudoPrefabManagerStub manager, int players)
    {
        var setup = typeof(LevelConfigSetup).GetMethod("SetupConfig", new[] { typeof(LevelInfoSO), typeof(int) });
        if (setup != null)
            return (LevelConfigBase)setup.Invoke(null, new object[] { manager.levelInfo, players });
        setup = typeof(LevelConfigSetup).GetMethod("SetupConfig",
            new[] { typeof(PseudoPrefabSO), typeof(LevelInfoSO), typeof(int) });
        if (setup == null || !UsesSceneTemplate)
            throw new MissingMethodException(typeof(LevelConfigSetup).FullName, "SetupConfig");
        return (LevelConfigBase)setup.Invoke(null, new object[] { GetSceneTemplate(manager), manager.levelInfo, players });
    }
}
