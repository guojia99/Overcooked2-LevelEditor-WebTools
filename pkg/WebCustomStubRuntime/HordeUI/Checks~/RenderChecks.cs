using System;
using CustomStub;
using GameModes.Horde;
using HarmonyLib;
using LevelEditorStub;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

internal static class RenderChecks
{
    private static int s_checks;
    private static int s_scene;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        s_checks++;
    }

    private static void Near(float actual, float expected, string message)
    {
        Check(Math.Abs(actual - expected) < 0.004f, message + " actual=" + actual + " expected=" + expected);
    }

    private sealed class Scenario : IDisposable
    {
        internal readonly GameObject canvasObject = new GameObject("HoverIconCanvas");
        internal readonly GameObject door = new GameObject("Marked door");
        internal readonly GameObject follow = new GameObject("ui_transform_order");
        internal readonly GameObject menu = new GameObject("Native menu");
        internal readonly Canvas canvas;
        internal readonly HordeOrderUIController controller;
        internal readonly UI_Move move;
        internal readonly RectTransformExtension extension;
        internal readonly Graphic ingredients;
        internal readonly Scene scene;
        internal readonly int sibling;

        internal Scenario(Vector2 pivot, Rect canvasPixels, Rect viewport, float scale, bool inactive)
        {
            Camera.main = new Camera { pixelRect = viewport };
            canvasObject.transform.pivot = pivot;
            canvasObject.transform.localScale = new Vector3(scale, scale, 1f);
            var width = canvasPixels.width / scale; var height = canvasPixels.height / scale;
            canvasObject.transform.rect = new Rect(-width * pivot.x, -height * pivot.y, width, height);
            canvasObject.transform.localPosition = new Vector3(canvasPixels.x + canvasPixels.width * pivot.x,
                canvasPixels.y + canvasPixels.height * pivot.y, 0f);
            canvas = canvasObject.AddComponent<Canvas>();
            follow.transform.SetParent(door.transform, false);
            follow.transform.position = new Vector3(900f, 400f, 10f);
            door.AddComponent<SpecificPseudoPrefabTag>().prefabTag = "HordeOrderUI|";
            door.activeSelf = !inactive;
            new GameObject("Before menu").transform.SetParent(canvasObject.transform, false);
            menu.transform.SetParent(canvasObject.transform, false);
            menu.transform.rect = new Rect(-1f, -1f, 2f, 2f);
            sibling = menu.transform.GetSiblingIndex();
            new GameObject("After menu").transform.SetParent(canvasObject.transform, false);
            move = menu.AddComponent<UI_Move>(); move.Offset = new Vector2(345f, 123f);
            extension = menu.AddComponent<RectTransformExtension>();
            controller = menu.AddComponent<HordeOrderUIController>();
            controller.anchorOffset = new Vector2(0.015f, -0.025f);
            AddGraphic("Dish outside root", new Rect(-90f, -10f, 100f, 100f));
            ingredients = AddGraphic("Ingredients outside root", new Rect(10f, 0f, 250f, 100f));
            var hidden = AddGraphic("Transparent huge graphic", new Rect(-900f, -900f, 8000f, 8000f));
            hidden.color = new Color();
            var disabled = AddGraphic("Disabled huge graphic", new Rect(-900f, -900f, 8000f, 8000f));
            disabled.enabled = false;
            var faded = AddGraphic("Renderer transparent huge graphic", new Rect(-900f, -900f, 8000f, 8000f));
            faded.canvasRenderer.alpha = 0f;
            scene = new Scene { handle = ++s_scene, data = new SceneData { roots = new[] { canvasObject, door } } };
        }

        private Graphic AddGraphic(string name, Rect rect)
        {
            var go = new GameObject(name);
            go.transform.SetParent(menu.transform, false); go.transform.rect = rect;
            return go.AddComponent<Graphic>();
        }

        internal HordeOrderUILayout layout { get { return menu.GetComponent<HordeOrderUILayout>(); } }
        internal RectTransform frame { get { return menu.transform.parent as RectTransform; } }

        internal void Start()
        {
            HordeOrderUIRuntime.RegisterScene(scene);
            door.activeSelf = true;
            controller.Setup(follow.transform, null, null);
        }

        internal HordeOrderUIBounds Bounds()
        {
            var result = new HordeOrderUIBounds(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            var corners = new Vector3[4];
            foreach (var graphic in menu.GetComponentsInChildren<Graphic>(true))
            {
                if (!graphic.enabled || graphic.color.a <= 0f || graphic.canvasRenderer.GetAlpha() <= 0f) continue;
                graphic.rectTransform.GetWorldCorners(corners);
                foreach (var corner in corners) result.Include(corner.x, corner.y);
            }
            return result;
        }

        internal void CheckNativeOffset()
        {
            var anchor = Camera.main.WorldToViewportPoint(follow.transform.position);
            var size = canvasObject.transform.rect.size;
            Near(move.Offset.x, (anchor.x + controller.anchorOffset.x) * size.x, "Native shader X offset restored");
            Near(move.Offset.y, (anchor.y + controller.anchorOffset.y) * size.y, "Native shader Y offset restored");
        }

        public void Dispose()
        {
            HordeOrderUIRuntime.OnSceneChanged();
            Check(Canvas.SubscriberCount == 0, "Scene cleanup removes every render subscription");
            Check(Harmony.PatchCount == 0, "Scene cleanup removes the cold setup hook");
            Object.Destroy(canvasObject); Object.Destroy(door);
        }
    }

    private static Scenario Standard(Vector2 pivot, bool inactive)
    {
        return new Scenario(pivot, new Rect(0f, 0f, 1920f, 1080f), new Rect(0f, 0f, 1920f, 1080f), 1f, inactive);
    }

    internal static void Run()
    {
        foreach (var pivot in new[] { new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.25f, 1f) })
            using (var scenario = Standard(pivot, true))
            {
                HordeOrderUIRuntime.RegisterScene(scenario.scene);
                Check(Harmony.PatchCount == 1, "An initially inactive marked door installs the cold callback");
                HordeOrderUIRuntime.RegisterScene(scenario.scene);
                Check(scenario.scene.data.scans == 1, "Repeated healing does not rescan inactive tags");
                scenario.Start();
                Check(scenario.layout != null && Canvas.SubscriberCount == 1, "Setup attaches exactly one helper");
                Near(scenario.frame.pivot.x, pivot.x, "Frame retains a noncenter parent pivot");
                Canvas.Render();
                var bounds = scenario.Bounds();
                Near((bounds.MinX + bounds.MaxX) * 0.5f, 900f, "Whole card centers over its own projected door");
                Near(bounds.MinY, 408f, "Whole card clears its door by eight physical pixels");
                Near(bounds.Width, 350f, "Bounds include the negative-X dish outside the root");
                Near(scenario.move.Offset.x, 0f, "Native shader X translation is neutralized");
                Near(scenario.move.Offset.y, 0f, "Native shader Y translation is neutralized");
                var framePosition = scenario.frame.position;
                for (var i = 0; i < 5; i++) Canvas.Render();
                Near(scenario.frame.position.x, framePosition.x, "Repeated render callbacks keep stable frame X");
                Near(scenario.frame.position.y, framePosition.y, "Repeated render callbacks keep stable frame Y");
                Near(scenario.Bounds().MinX, bounds.MinX, "Repeated callbacks keep stable visual X");

                var ordinaryDoor = new GameObject("Ordinary door");
                var ordinaryMenu = new GameObject("Ordinary menu");
                ordinaryMenu.transform.SetParent(scenario.canvasObject.transform, false);
                var ordinaryMove = ordinaryMenu.AddComponent<UI_Move>(); ordinaryMove.Offset = new Vector2(444f, 222f);
                ordinaryMenu.AddComponent<HordeOrderUIController>().Setup(ordinaryDoor.transform, null, null);
                Canvas.Render();
                Check(ordinaryMenu.GetComponent<HordeOrderUILayout>() == null, "An unmarked door has no helper");
                Near(ordinaryMove.Offset.x, 444f, "Unmarked shader X translation is preserved");
                Near(ordinaryMove.Offset.y, 222f, "Unmarked shader Y translation is preserved");
                Object.Destroy(ordinaryDoor);

                scenario.extension.PixelOffset = new Vector2(20f, -12f);
                scenario.menu.transform.localPosition = new Vector3(20f, -12f, 0f);
                Canvas.Render();
                bounds = scenario.Bounds();
                Near((bounds.MinX + bounds.MaxX) * 0.5f, 920f, "Native animation X offset is retained once");
                Near(bounds.MinY, 396f, "Native animation Y offset is retained once");
                scenario.menu.transform.localScale = new Vector3(0.5f, 0.5f, 1f);
                Canvas.Render();
                Near(scenario.Bounds().Width, 175f, "Native appearance animation scale is preserved");
                scenario.menu.transform.localScale = Vector3.one;
                scenario.extension.PixelOffset = Vector2.zero; scenario.menu.transform.localPosition = Vector3.zero;
                scenario.ingredients.rectTransform.rect = new Rect(10f, 0f, 6000f, 100f);
                Canvas.Render();
                Check(scenario.frame.localScale.x < 1f, "A recipe wider than the viewport is uniformly fitted");
                bounds = scenario.Bounds();
                Check(bounds.MinX >= 7.998f && bounds.MaxX <= 1912.002f, "Fitted full graphic width remains on screen");
                scenario.ingredients.rectTransform.rect = new Rect(10f, 0f, 250f, 100f);
                Canvas.Render();
                Near(scenario.frame.localScale.x, 1f, "A shorter recipe recovers original scale");
                Near(scenario.Bounds().Width, 350f, "Scale recovery restores the original visible width");

                scenario.layout.enabled = false;
                Check(Canvas.SubscriberCount == 0, "Disabling a helper detaches its render event");
                Near(scenario.frame.localScale.x, 1f, "Disabling restores frame scale");
                Near(scenario.frame.anchoredPosition.x, 0f, "Disabling restores frame translation");
                scenario.CheckNativeOffset();
                scenario.layout.enabled = true; Canvas.Render();
                Check(Canvas.SubscriberCount == 1, "Re-enabling subscribes once");
                Near(scenario.move.Offset.x, 0f, "Re-enabling resumes shader neutralization");
                scenario.layout.Release();
                Check(Canvas.SubscriberCount == 0, "Release removes the render subscription");
                Check(scenario.menu.transform.parent == scenario.canvasObject.transform, "Release restores the original parent");
                Check(scenario.menu.transform.GetSiblingIndex() == scenario.sibling, "Release restores sibling draw order");
                scenario.CheckNativeOffset();
                scenario.controller.Setup(scenario.follow.transform, null, null); Canvas.Render();
                Check(Canvas.SubscriberCount == 1, "Setup after Release reinitializes one helper");
                Object.Destroy(scenario.menu);
                Check(Canvas.SubscriberCount == 0, "Native menu destruction unsubscribes immediately");
                Check(scenario.canvasObject.transform.children.Count == 3, "Native destruction removes the fitting frame");
            }

        using (var scenario = new Scenario(new Vector2(0.25f, 0.75f), new Rect(120f, 60f, 1680f, 960f),
            new Rect(240f, 0f, 1440f, 1080f), 0.5f, false))
        {
            scenario.Start(); Canvas.Render();
            Near(scenario.Bounds().MinY, 408f, "Canvas scaling preserves the eight-pixel door gap");
            scenario.follow.transform.position = new Vector3(2200f, 1400f, 10f); Canvas.Render();
            var bounds = scenario.Bounds();
            Check(bounds.MinX >= 247.998f && bounds.MaxX <= 1672.002f, "Camera viewport and canvas letterbox intersect horizontally");
            Check(bounds.MinY >= 67.998f && bounds.MaxY <= 1012.002f, "Camera viewport and canvas letterbox intersect vertically");
            Near(bounds.MaxX, 1672f, "Right clamp uses physical screen padding");
            Near(bounds.MaxY, 1012f, "Top clamp uses physical screen padding");
            scenario.follow.transform.position = new Vector3(900f, 400f, -1f); Canvas.Render();
            Near(scenario.frame.localScale.x, 0f, "A behind-camera anchor hides the menu");
            scenario.follow.transform.position = new Vector3(900f, 400f, 10f); Canvas.Render();
            Near(scenario.frame.localScale.x, 1f, "A returning anchor recovers visibility");
        }
        Check(StubLog.Warnings.Count == 0, "Render/lifecycle checks have no swallowed failures");
        Console.WriteLine("Horde order UI production render/lifecycle passed " + s_checks + " checks.");
    }
}
