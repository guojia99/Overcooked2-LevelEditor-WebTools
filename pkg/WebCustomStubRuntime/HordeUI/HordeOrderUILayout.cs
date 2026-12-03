using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace CustomStub
{
    // One instance per marked door menu. Native recipe, animation and delivery
    // controllers continue to own the menu itself and its lifetime.
    internal sealed class HordeOrderUILayout : MonoBehaviour
    {
        private const float GapPixels = 8f;
        private readonly Vector3[] m_corners = new Vector3[4];
        private RectTransform m_menu;
        private Transform m_follow;
        private Transform m_originalParent;
        private int m_originalSibling;
        private RectTransform m_frame;
        private Canvas m_canvas;
        private RectTransform m_canvasRect;
        private Component m_move;
        private PropertyInfo m_moveOffset;
        private Component m_extension;
        private PropertyInfo m_pixelOffset;
        private Vector2 m_pixelOrigin;
        private Vector2 m_nativeAnchor;
        private Graphic[] m_graphics;
        private bool m_dirty = true;
        private bool m_ready;
        private bool m_subscribed;

        internal void Initialize(Component controller, Transform follow)
        {
            if (m_ready)
            {
                m_follow = follow;
                m_pixelOrigin = (Vector2)m_pixelOffset.GetValue(m_extension, null);
                m_dirty = true;
                return;
            }
            m_menu = controller.transform as RectTransform;
            m_follow = follow;
            m_canvas = controller.GetComponentInParent<Canvas>();
            if (m_menu == null || m_canvas == null) throw new InvalidOperationException("Menu has no canvas");
            m_canvasRect = m_canvas.transform as RectTransform;
            m_move = controller.GetComponent(GameApi.Find("UI_Move"));
            m_extension = controller.GetComponent(GameApi.Find("RectTransformExtension"));
            if (m_move == null || m_extension == null) throw new MissingMemberException("Native menu positioning components");
            m_moveOffset = m_move.GetType().GetProperty("Offset");
            m_pixelOffset = m_extension.GetType().GetProperty("PixelOffset");
            var getAnchor = controller.GetType().GetMethod("GetOffset");
            if (m_moveOffset == null || m_pixelOffset == null || getAnchor == null)
                throw new MissingMemberException("Native menu positioning properties");
            m_nativeAnchor = (Vector2)getAnchor.Invoke(controller, null);
            m_pixelOrigin = (Vector2)m_pixelOffset.GetValue(m_extension, null);
            CreateFrame();
            m_ready = true;
            Subscribe();
        }

        private void CreateFrame()
        {
            m_originalParent = m_menu.parent;
            var parentRect = m_originalParent as RectTransform;
            if (parentRect == null) throw new InvalidOperationException("Menu parent has no rectangle");
            m_originalSibling = m_menu.GetSiblingIndex();
            var frame = new GameObject("Horde Order UI Layout", typeof(RectTransform));
            frame.layer = gameObject.layer;
            m_frame = (RectTransform)frame.transform;
            m_frame.SetParent(m_originalParent, false);
            m_frame.pivot = parentRect.pivot;
            m_frame.anchorMin = Vector2.zero;
            m_frame.anchorMax = Vector2.one;
            m_frame.offsetMin = Vector2.zero;
            m_frame.offsetMax = Vector2.zero;
            m_frame.SetSiblingIndex(m_originalSibling);
            m_menu.SetParent(m_frame, false);
        }

        private void OnEnable() { Subscribe(); }

        private void Subscribe()
        {
            if (m_subscribed) return;
            Canvas.willRenderCanvases += BeforeRender;
            m_subscribed = true;
        }

        private void OnDisable()
        {
            Unsubscribe();
            ResetFrame();
            RestoreNativeOffset();
        }

        private void Unsubscribe()
        {
            if (!m_subscribed) return;
            Canvas.willRenderCanvases -= BeforeRender;
            m_subscribed = false;
        }

        private void OnTransformChildrenChanged() { m_dirty = true; }

        private void BeforeRender()
        {
            if (!m_ready || m_menu == null || m_follow == null || m_frame == null || m_canvasRect == null) return;
            try
            {
                // The frame is independent of native RectTransformExtension.
                // Resetting it makes multiple canvas callbacks and scale recovery idempotent.
                ResetFrame();
                var camera = Camera.main;
                if (camera == null) return;
                var screenAnchor = camera.WorldToScreenPoint(m_follow.position);
                if (screenAnchor.z <= 0f)
                {
                    m_frame.localScale = Vector3.zero;
                    return;
                }
                var rootCanvas = m_canvas.rootCanvas;
                var uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
                Vector2 anchor;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(m_canvasRect, screenAnchor, uiCamera, out anchor)) return;
                HordeOrderUIBounds available;
                Vector2 pixelSize;
                if (!TryViewport(camera.pixelRect, uiCamera, out available, out pixelSize)) return;

                // UI_Move applies a shader-only translation, invisible to GetWorldCorners.
                // Neutralize that translation on this menu and position its frame instead,
                // so descendant rectangles describe the actual rendered bounds after fitting.
                m_moveOffset.SetValue(m_move, Vector2.zero, null);
                HordeOrderUIBounds visual;
                if (!TryMeasure(out visual)) return;
                var fit = HordeOrderUIGeometry.Fit(visual, available);
                if (fit < 1f)
                {
                    m_frame.localScale = Vector3.one * fit;
                    if (!TryMeasure(out visual)) return;
                }
                // Native animations accumulate PixelOffset. Retain their positional
                // movement while replacing the static left/right card alignment.
                var animationOffset = ((Vector2)m_pixelOffset.GetValue(m_extension, null) - m_pixelOrigin) * fit;
                float x, y;
                HordeOrderUIGeometry.Place(visual, available, anchor.x + animationOffset.x,
                    anchor.y + animationOffset.y, GapPixels * pixelSize.y, out x, out y);
                m_frame.position += m_canvasRect.TransformVector(new Vector3(x, y, 0f));
            }
            catch (Exception ex)
            {
                HordeOrderUIRuntime.WarnOnce("Menu layout disabled", ex);
                Release();
                enabled = false;
            }
        }

        private bool TryViewport(Rect viewport, Camera uiCamera, out HordeOrderUIBounds available, out Vector2 pixelSize)
        {
            available = new HordeOrderUIBounds();
            pixelSize = Vector2.one;
            viewport = Rect.MinMaxRect(Mathf.Max(0f, viewport.xMin), Mathf.Max(0f, viewport.yMin),
                Mathf.Min(Screen.width, viewport.xMax), Mathf.Min(Screen.height, viewport.yMax));
            if (viewport.width <= 0f || viewport.height <= 0f) return false;
            Vector2 min, max;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(m_canvasRect, viewport.min, uiCamera, out min)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(m_canvasRect, viewport.max, uiCamera, out max)) return false;
            pixelSize = new Vector2(Mathf.Abs(max.x - min.x) / viewport.width, Mathf.Abs(max.y - min.y) / viewport.height);
            var canvas = m_canvasRect.rect;
            available = new HordeOrderUIBounds(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y),
                Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y)).Intersect(
                new HordeOrderUIBounds(canvas.xMin, canvas.yMin, canvas.xMax, canvas.yMax));
            if (!available.IsValid) return false;
            available = available.Inset(GapPixels * pixelSize.x, GapPixels * pixelSize.y);
            return available.IsValid;
        }

        private bool TryMeasure(out HordeOrderUIBounds bounds)
        {
            bounds = new HordeOrderUIBounds(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            if (m_dirty || m_graphics == null)
            {
                m_graphics = GetComponentsInChildren<Graphic>(true);
                m_dirty = false;
            }
            foreach (var graphic in m_graphics)
            {
                if (graphic == null || !graphic.enabled || !graphic.gameObject.activeInHierarchy
                    || graphic.color.a <= 0f || graphic.canvasRenderer.GetAlpha() <= 0f) continue;
                graphic.rectTransform.GetWorldCorners(m_corners);
                for (var i = 0; i < m_corners.Length; i++)
                {
                    var point = m_canvasRect.InverseTransformPoint(m_corners[i]);
                    if (!HordeOrderUIBounds.Finite(point.x) || !HordeOrderUIBounds.Finite(point.y)) continue;
                    bounds.Include(point.x, point.y);
                }
            }
            return bounds.IsValid;
        }

        private void ResetFrame()
        {
            if (m_frame == null) return;
            m_frame.localScale = Vector3.one;
            m_frame.anchoredPosition = Vector2.zero;
        }

        private void RestoreNativeOffset()
        {
            if (!m_ready || m_move == null || m_follow == null || m_canvasRect == null) return;
            try
            {
                var camera = Camera.main;
                if (camera == null) return;
                var anchor = camera.WorldToViewportPoint(m_follow.position);
                var size = m_canvasRect.rect.size;
                m_moveOffset.SetValue(m_move, new Vector2((anchor.x + m_nativeAnchor.x) * size.x,
                    (anchor.y + m_nativeAnchor.y) * size.y), null);
            }
            catch (Exception ex) { HordeOrderUIRuntime.WarnOnce("Could not restore native menu offset", ex); }
        }

        internal void Release()
        {
            Unsubscribe();
            ResetFrame();
            RestoreNativeOffset();
            m_ready = false;
            if (m_frame == null) return;
            if (m_menu != null && m_menu.parent == m_frame)
            {
                m_menu.SetParent(m_originalParent, false);
                m_menu.SetSiblingIndex(m_originalSibling);
            }
            Destroy(m_frame.gameObject);
            m_frame = null;
        }

        private void OnDestroy()
        {
            Unsubscribe();
            HordeOrderUIRuntime.Forget(this);
            // The native owner destroys the menu after its exit animation. Its
            // now-empty frame must leave the canvas with it. Release handles the
            // separate case where the feature is removed while the menu is alive.
            if (m_frame != null) Destroy(m_frame.gameObject);
        }
    }
}
