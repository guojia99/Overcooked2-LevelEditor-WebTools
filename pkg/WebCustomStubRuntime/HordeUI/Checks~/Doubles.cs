using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        internal static void Lifecycle(object value, string method)
        {
            var callback = value.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance);
            if (callback != null) callback.Invoke(value, null);
        }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null) || value.destroyed) return;
            value.destroyed = true;
            var go = value as GameObject;
            if (!ReferenceEquals(go, null))
            {
                foreach (var child in go.transform.children.ToArray()) Destroy(child.gameObject);
                foreach (var component in go.components.ToArray()) Destroy(component);
                go.transform.SetParent(null, false);
                return;
            }
            var behaviour = value as MonoBehaviour;
            if (!ReferenceEquals(behaviour, null)) { Lifecycle(behaviour, "OnDisable"); Lifecycle(behaviour, "OnDestroy"); }
            var member = value as Component;
            if (!ReferenceEquals(member, null)) member.gameObject.components.Remove(member);
        }
        public static bool operator ==(Object left, Object right)
        {
            var leftNull = ReferenceEquals(left, null) || left.destroyed;
            var rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public Component GetComponent(Type type) { return gameObject.GetComponent(type); }
        public T[] GetComponents<T>() where T : Component { return gameObject.GetComponents<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component { return gameObject.GetComponentsInChildren<T>(inactive); }
        public T GetComponentInParent<T>() where T : Component
        {
            for (var current = transform; current != null; current = current.parent)
            {
                var result = current.GetComponent<T>();
                if (result != null) return result;
            }
            return null;
        }
    }

    public class MonoBehaviour : Component
    {
        private bool m_enabled = true;
        public bool enabled
        {
            get { return m_enabled; }
            set
            {
                if (m_enabled == value) return;
                m_enabled = value;
                if (gameObject.activeInHierarchy) Lifecycle(this, value ? "OnEnable" : "OnDisable");
            }
        }
    }

    public class GameObject : Object
    {
        public string name;
        public int layer;
        public bool activeSelf = true;
        internal readonly List<Component> components = new List<Component>();
        public readonly RectTransform transform;
        public GameObject(string name, params Type[] types)
        {
            this.name = name; transform = new RectTransform(); transform.gameObject = this; components.Add(transform);
            foreach (var type in types) if (type != typeof(RectTransform)) AddComponent(type);
        }
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public T AddComponent<T>() where T : Component { return (T)AddComponent(typeof(T)); }
        public Component AddComponent(Type type)
        {
            var component = (Component)Activator.CreateInstance(type, true);
            component.gameObject = this; components.Add(component);
            Lifecycle(component, "Awake");
            if (activeInHierarchy) Lifecycle(component, "OnEnable");
            return component;
        }
        public Component GetComponent(Type type)
        {
            if (type == null) throw new ArgumentNullException("type");
            foreach (var component in components) if (component != null && type.IsInstanceOfType(component)) return component;
            return null;
        }
        public T GetComponent<T>() where T : Component { return GetComponent(typeof(T)) as T; }
        public T[] GetComponents<T>() where T : Component
        {
            var result = new List<T>();
            foreach (var component in components) if (component is T) result.Add((T)component);
            return result.ToArray();
        }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component
        {
            var result = new List<T>();
            if (inactive || activeInHierarchy) result.AddRange(GetComponents<T>());
            foreach (var child in transform.children) result.AddRange(child.gameObject.GetComponentsInChildren<T>(inactive));
            return result.ToArray();
        }
    }

    public class Transform : Component
    {
        public readonly List<Transform> children = new List<Transform>();
        public Transform parent;
        public Vector3 localPosition;
        public Vector3 localScale = Vector3.one;
        public Vector3 lossyScale { get { return parent == null ? localScale : Vector3.Scale(parent.lossyScale, localScale); } }
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.TransformPoint(localPosition); }
            set { localPosition = parent == null ? value : parent.InverseTransformPoint(value); }
        }
        public Vector3 TransformPoint(Vector3 point) { return position + Vector3.Scale(lossyScale, point); }
        public Vector3 TransformVector(Vector3 vector) { return Vector3.Scale(lossyScale, vector); }
        public Vector3 InverseTransformPoint(Vector3 point)
        {
            var delta = point - position; var scale = lossyScale;
            return new Vector3(delta.x / scale.x, delta.y / scale.y, delta.z / scale.z);
        }
        public void SetParent(Transform value, bool worldPositionStays)
        {
            if (parent != null) parent.children.Remove(this);
            parent = value;
            if (parent != null) parent.children.Add(this);
        }
        public int GetSiblingIndex() { return parent == null ? 0 : parent.children.IndexOf(this); }
        public void SetSiblingIndex(int index)
        {
            if (parent == null) return;
            parent.children.Remove(this); parent.children.Insert(Math.Min(index, parent.children.Count), this);
        }
    }

    public class RectTransform : Transform
    {
        private Rect m_rect = new Rect(0f, 0f, 1f, 1f);
        public Vector2 anchorMin, anchorMax, offsetMin, offsetMax;
        public Vector2 pivot = new Vector2(0.5f, 0.5f);
        public Vector2 anchoredPosition
        {
            get { return localPosition; }
            set { localPosition = new Vector3(value.x, value.y, localPosition.z); }
        }
        public Rect rect
        {
            get
            {
                var parentRect = parent as RectTransform;
                if (parentRect != null && anchorMax.x == 1f && anchorMax.y == 1f)
                    return new Rect(-parentRect.rect.width * pivot.x, -parentRect.rect.height * pivot.y, parentRect.rect.width, parentRect.rect.height);
                return m_rect;
            }
            set { m_rect = value; }
        }
        public void GetWorldCorners(Vector3[] corners)
        {
            var bounds = rect;
            corners[0] = TransformPoint(new Vector3(bounds.xMin, bounds.yMin, 0f));
            corners[1] = TransformPoint(new Vector3(bounds.xMin, bounds.yMax, 0f));
            corners[2] = TransformPoint(new Vector3(bounds.xMax, bounds.yMax, 0f));
            corners[3] = TransformPoint(new Vector3(bounds.xMax, bounds.yMin, 0f));
        }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator *(Vector3 a, float b) { return new Vector3(a.x * b, a.y * b, a.z * b); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 Scale(Vector3 a, Vector3 b) { return new Vector3(a.x * b.x, a.y * b.y, a.z * b.z); }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin { get { return x; } } public float xMax { get { return x + width; } }
        public float yMin { get { return y; } } public float yMax { get { return y + height; } }
        public Vector2 min { get { return new Vector2(xMin, yMin); } }
        public Vector2 max { get { return new Vector2(xMax, yMax); } }
        public Vector2 size { get { return new Vector2(width, height); } }
        public static Rect MinMaxRect(float xMin, float yMin, float xMax, float yMax) { return new Rect(xMin, yMin, xMax - xMin, yMax - yMin); }
    }

    public class Camera
    {
        public static Camera main;
        public Rect pixelRect = new Rect(0f, 0f, 1920f, 1080f);
        public Vector3 WorldToScreenPoint(Vector3 value) { return value; }
        public Vector3 WorldToViewportPoint(Vector3 value)
        {
            return new Vector3((value.x - pixelRect.xMin) / pixelRect.width, (value.y - pixelRect.yMin) / pixelRect.height, value.z);
        }
    }
    public enum RenderMode { ScreenSpaceOverlay, ScreenSpaceCamera, WorldSpace }
    public class Canvas : MonoBehaviour
    {
        public static event Action willRenderCanvases;
        public Canvas rootCanvas { get { return this; } }
        public RenderMode renderMode;
        public Camera worldCamera;
        public static int SubscriberCount { get { return willRenderCanvases == null ? 0 : willRenderCanvases.GetInvocationList().Length; } }
        public static void Render() { if (willRenderCanvases != null) willRenderCanvases(); }
    }
    public static class RectTransformUtility
    {
        public static bool ScreenPointToLocalPointInRectangle(RectTransform rect, Vector2 point, Camera camera, out Vector2 local)
        {
            local = rect.InverseTransformPoint(new Vector3(point.x, point.y, 0f)); return true;
        }
    }
    public static class Screen { public static int width = 1920, height = 1080; }
    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Abs(float value) { return Math.Abs(value); }
    }
    public struct Color { public float a; public static Color white { get { return new Color { a = 1f }; } } }
    public class CanvasRenderer { public float alpha = 1f; public float GetAlpha() { return alpha; } }
}

namespace UnityEngine.UI
{
    public class Graphic : UnityEngine.MonoBehaviour
    {
        public UnityEngine.Color color = UnityEngine.Color.white;
        public readonly UnityEngine.CanvasRenderer canvasRenderer = new UnityEngine.CanvasRenderer();
        public UnityEngine.RectTransform rectTransform { get { return (UnityEngine.RectTransform)transform; } }
    }
}

namespace UnityEngine.SceneManagement
{
    public sealed class SceneData
    {
        public int scans;
        public UnityEngine.GameObject[] roots;
    }
    public struct Scene
    {
        public int handle;
        public SceneData data;
        public UnityEngine.GameObject[] GetRootGameObjects() { data.scans++; return data.roots; }
        public static bool operator ==(Scene a, Scene b) { return a.handle == b.handle; }
        public static bool operator !=(Scene a, Scene b) { return a.handle != b.handle; }
        public override bool Equals(object other) { return other is Scene && ((Scene)other).handle == handle; }
        public override int GetHashCode() { return handle; }
    }
}

namespace LevelEditorStub
{
    public class SpecificPseudoPrefabTag : UnityEngine.MonoBehaviour { public string prefabTag; }
}

namespace HarmonyLib
{
    public enum HarmonyPatchType { Postfix }
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(MethodInfo method) { this.method = method; }
    }
    public sealed class Harmony
    {
        private readonly string m_id;
        private static readonly Dictionary<string, MethodInfo> Postfixes = new Dictionary<string, MethodInfo>();
        public Harmony(string id) { m_id = id; }
        public void Patch(MethodInfo target, object prefix, HarmonyMethod postfix) { Postfixes.Add(m_id, postfix.method); }
        public void Unpatch(MethodInfo target, HarmonyPatchType type, string id) { Postfixes.Remove(id); }
        public static int PatchCount { get { return Postfixes.Count; } }
        public static void Dispatch(object instance, UnityEngine.Transform follow)
        {
            foreach (var method in new List<MethodInfo>(Postfixes.Values)) method.Invoke(null, new[] { instance, follow });
        }
    }
}

public class UI_Move : UnityEngine.MonoBehaviour { public UnityEngine.Vector2 Offset { get; set; } }
public class RectTransformExtension : UnityEngine.MonoBehaviour { public UnityEngine.Vector2 PixelOffset { get; set; } }

namespace GameModes.Horde
{
    public class HordeOrderUIController : UnityEngine.MonoBehaviour
    {
        public UnityEngine.Vector2 anchorOffset;
        public UnityEngine.Vector2 GetOffset() { return anchorOffset; }
        public void Setup(UnityEngine.Transform follow, object recipe, object anchor) { HarmonyLib.Harmony.Dispatch(this, follow); }
    }
}

namespace CustomStub
{
    internal static class GameApi
    {
        internal static Type Find(string name)
        {
            if (name == "UI_Move") return typeof(UI_Move);
            if (name == "RectTransformExtension") return typeof(RectTransformExtension);
            return name == "GameModes.Horde.HordeOrderUIController" ? typeof(GameModes.Horde.HordeOrderUIController) : null;
        }
    }
    internal static class StubLog
    {
        internal static readonly List<string> Warnings = new List<string>();
        internal static void LogWarn(string value) { Warnings.Add(value); }
    }
}
