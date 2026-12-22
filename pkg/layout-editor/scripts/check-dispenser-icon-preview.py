#!/usr/bin/env python3
"""Exercise the host's actual dispenser Setup and editor icon sync using C# 4 doubles."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
helpers = runpy.run_path(str(Path(__file__).with_name('check-community-runtime-regressions.py')))
extract, run_harness = helpers['extract'], helpers['run_harness']

HARNESS = r'''
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
    class Object {
        public static PseudoPrefabDispenser[] Scene;
        public static T[] FindObjectsOfType<T>() { return (T[])(object)Scene; }
    }
    class GameObject {
        public string name = "crate";
        public List<object> components = new List<object>();
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return components.Find(x => x is T) as T; }
        public T RequireInterface<T>() where T : class { return GetComponent<T>(); }
    }
    class Transform {
        public Renderer lid;
        public Transform FindChildRecursive(string name) { return this; }
        public T GetComponent<T>() where T : class { return lid as T; }
    }
    class Renderer {
        Material[] values;
        public int writes;
        public Material[] sharedMaterials {
            get { return (Material[])values.Clone(); }
            set { values = (Material[])value.Clone(); writes++; }
        }
    }
    class MeshRenderer : Renderer {}
    class SkinnedMeshRenderer : Renderer {}
    class MeshFilter {}
    class Texture { public int width = 512, height = 512; }
    struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x=x; this.y=y; } }
    class Material {
        public Texture mainTexture;
        public Vector2 mainTextureOffset, mainTextureScale;
        public Material(Material source = null) {}
    }
}
class Backpack {}
class WorkableItem { public GameObject GetNextPrefab() { return null; } }
class PickupItemSpawner { public GameObject m_itemPrefab; }
class ItemCrateCosmeticDecisions {
    public string m_crateLidMeshName = "m_sk_crate_01_Image";
    public int m_materialNumber;
    public Vector2 m_uvScale = new Vector2(2,2);
}
class Rect { public float x, y = 32, width = 32, height = 32; }
class SubTexture2D { public Texture m_atlasTexture; public Rect m_subRect = new Rect(); }
interface ISpawnableItem { SubTexture2D GetSubTexture(); }
class Ingredient : ISpawnableItem {
    public SubTexture2D icon;
    public SubTexture2D GetSubTexture() { return icon; }
}
class PseudoPrefabSO { public GameObject asset; }
class PseudoPrefabDispenserStub { public PseudoPrefabSO pseudoPrefabSO, spawnerItemPrefabSO; }
class RecipeHelper { public static GameObject GetIngredientPrefabForOptional(PseudoPrefabSO so) { return so.asset; } }
class LayoutEditorCookingUtensilGuard {
    public static int reads;
    public static GameObject LoadedPrefabOrNull(PseudoPrefabSO so) { reads++; return so.asset; }
}
class LayoutEditorLog {
    public static void Log(string text) {}
    public static void LogWarning(string text) { throw new Exception(text); }
}
class PseudoPrefab : GameObject {
    public PseudoPrefabDispenserStub stub;
    public GameObject gameObject { get { return this; } }
    public GameObject childGameObject;
    public virtual void Setup() {}
}
class PseudoPrefabDispenser : PseudoPrefab {
    HOST_SETUP
}
class LayoutEditorDispenserIconFix {
    const string Tag = "[dispenser-icon] ";
    public static Action AfterRandomCrateSync;
    EDITOR_METHODS
}
class Checks {
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    static readonly Texture atlas = new Texture();
    static readonly Material tomato = new Material { mainTexture = atlas };
    static readonly Material trim = new Material();
    static GameObject Crate(int slot, bool skinned) {
        var go = new GameObject();
        var mats = slot == 0 ? new[] { tomato } : new[] { trim, tomato };
        go.components.Add(new PickupItemSpawner());
        go.components.Add(new ItemCrateCosmeticDecisions { m_materialNumber = slot });
        if (!skinned) go.components.Add(new MeshRenderer { sharedMaterials = mats });
        go.transform.lid = skinned ? (Renderer)new SkinnedMeshRenderer() : new MeshRenderer();
        go.transform.lid.sharedMaterials = mats;
        return go;
    }
    static PseudoPrefabDispenser Make(PseudoPrefabSO skin, int index, int slot = 0, bool skinned = false) {
        var item = new GameObject();
        item.components.Add(new Ingredient { icon = new SubTexture2D {
            m_atlasTexture = atlas, m_subRect = new Rect { x = index * 32 } } });
        var stub = new PseudoPrefabDispenserStub { pseudoPrefabSO = skin, spawnerItemPrefabSO = new PseudoPrefabSO { asset = item } };
        var d = new PseudoPrefabDispenser { childGameObject = Crate(slot, skinned), stub = stub };
        d.components.Add(stub);
        d.Setup();
        return d;
    }
    static void Main() {
        var skin = new PseudoPrefabSO { asset = Crate(0, false) };
        var names = new[] { "Tea", "Honeycomb", "Chocolate", "Carrot", "Egg", "Flour" };
        var scene = new List<PseudoPrefabDispenser>();
        for (int i = 1; i <= names.Length; i++) scene.Add(Make(skin, i));
        var milk = Make(new PseudoPrefabSO { asset = Crate(1, true) }, 7, 1, true);
        scene.Add(milk);
        var multi = new PseudoPrefabSO { asset = Crate(1, false) };
        var legacy = Make(multi, 8, 1);
        var child = legacy.childGameObject;
        var icon = child.transform.lid.sharedMaterials[1];
        // Older hosts write the ingredient to the seed on the root. The lid still has its original icon.
        child.GetComponent<MeshRenderer>().sharedMaterials = new[] { new Material(), icon };
        child.transform.lid.sharedMaterials = new[] { trim, tomato };
        scene.Add(legacy);
        var custom = Make(multi, 9, 1);
        var questionMark = new Material();
        custom.childGameObject.transform.lid.sharedMaterials = new[] { trim, questionMark };
        custom.childGameObject.GetComponent<MeshRenderer>().sharedMaterials = new[] { trim, icon };
        scene.Add(custom);
        UnityEngine.Object.Scene = scene.ToArray();
        int hooks = 0;
        LayoutEditorDispenserIconFix.AfterRandomCrateSync = delegate { hooks++; };
        for (int pass = 0; pass < 2; pass++) {
            LayoutEditorCookingUtensilGuard.reads = 0;
            LayoutEditorDispenserIconFix.SyncSeededIcons();
            for (int i = 0; i < names.Length; i++) {
                var lid = scene[i].childGameObject.transform.lid;
                var m = lid.sharedMaterials[0];
                Check(m.mainTexture == atlas && m.mainTextureOffset.x == (i+1)/16f, names[i] + " reverted to default tomato");
                Check(lid.writes == 2, names[i] + " lid was rewritten after Setup");
            }
            Check(child.transform.lid.sharedMaterials[1] == icon && child.transform.lid.writes == 4, "legacy icon sync must run once");
            Check(child.transform.lid.sharedMaterials[0] == trim, "unrelated lid material lost");
            Check(custom.childGameObject.transform.lid.sharedMaterials[1] == questionMark, "custom icon overwritten");
            Check(milk.childGameObject.transform.lid.sharedMaterials[1].mainTextureOffset.x == 7/16f, "skinned lid changed");
            Check(hooks == pass + 1, "post-sync hooks");
            Check(LayoutEditorCookingUtensilGuard.reads <= 2, "repeated prefab lookup for same skin");
        }
        Console.WriteLine("PASS: " + checks + " dispenser icon checks");
    }
}
'''

if __name__ == '__main__':
    host = (ROOT / 'Assets/Scripts/LevelEditor/PseudoPrefabDispenser.cs').read_text()
    editor = (ROOT / 'Assets/Editor/LayoutEditor/LayoutEditorDispenserIconFix.cs').read_text()
    setup = extract(host, r'public override void Setup\(')
    methods = [extract(editor, r'public static void SyncSeededIcons\('), extract(editor, r'private static string SafeName\(')]
    run_harness('dispenser-icons', HARNESS.replace('HOST_SETUP', setup).replace('EDITOR_METHODS', '\n'.join(methods)))
