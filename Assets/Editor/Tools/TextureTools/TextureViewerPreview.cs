using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TextureTools
{
    // Unity 2022.3 exposes its internal TextureInspector to the editor bridge assembly.
    [CustomEditor(typeof(Texture2D)), CanEditMultipleObjects]
    internal sealed class TextureViewerPreview : TextureInspector
    {
        private static readonly GUIContent FitButton = new GUIContent("适应", "双击复位，滚轮围绕预览区中心缩放，左键或中键拖动");
        private static readonly GUIContent ActualSizeButton = new GUIContent("1:1", "一个纹理像素对应一个屏幕像素");
        private readonly TextureViewport viewport = new TextureViewport();

        public override void OnPreviewSettings()
        {
            base.OnPreviewSettings();
            if (targets.Length != 1)
                return;

            if (GUILayout.Button(FitButton, EditorStyles.toolbarButton))
                viewport.Fit();

            if (GUILayout.Button(ActualSizeButton, EditorStyles.toolbarButton))
                viewport.ActualSize();
        }

        public override void OnPreviewGUI(Rect area, GUIStyle background)
        {
            if (targets.Length != 1 || !(target is Texture2D texture) || !texture ||
                texture.width <= 0 || texture.height <= 0 || area.width <= 0 || area.height <= 0)
            {
                base.OnPreviewGUI(area, background);
                return;
            }

            var size = new Vector2(texture.width, texture.height);
            using (new GUI.GroupScope(area))
            {
                var bounds = new Rect(Vector2.zero, area.size);
                viewport.UpdateBounds(bounds.size, size, EditorGUIUtility.pixelsPerPoint);
                HandleInput(bounds);
                if (Event.current.type != EventType.Repaint)
                    return;

                background.Draw(bounds, false, false, false, false);
                DrawTexture(texture, viewport.ImageRect);
                DrawZoomLabel(bounds, texture);
            }
        }

        private void DrawTexture(Texture2D texture, Rect image)
        {
            if (image.width <= texture.width)
            {
                base.OnPreviewGUI(image, GUIStyle.none);
                return;
            }

            // The native scroll view caps zoom at 1:1. Draw directly into the outer clip
            // so its inner clip cannot cut off a magnified image during panning.
            float mip = GetMipLevelForRendering();
            var filter = texture.filterMode;
            try
            {
                TextureUtil.SetFilterModeNoDirty(texture, FilterMode.Point);
                if (m_PreviewMode == PreviewMode.A)
                {
                    EditorGUI.DrawTextureAlpha(image, texture, ScaleMode.StretchToFill, 0, mip);
                    return;
                }

                var channels = m_PreviewMode switch
                {
                    PreviewMode.R => ColorWriteMask.Red | ColorWriteMask.Alpha,
                    PreviewMode.G => ColorWriteMask.Green | ColorWriteMask.Alpha,
                    PreviewMode.B => ColorWriteMask.Blue | ColorWriteMask.Alpha,
                    _ => ColorWriteMask.All
                };
                float exposure = GetExposureValueForTexture(texture);
                if (texture.alphaIsTransparency)
                    EditorGUI.DrawTextureTransparent(image, texture, ScaleMode.StretchToFill, 0, mip, channels, exposure);
                else
                    EditorGUI.DrawPreviewTexture(image, texture, null, ScaleMode.StretchToFill, 0, mip, channels, exposure);
            }
            finally
            {
                TextureUtil.SetFilterModeNoDirty(texture, filter);
            }
        }

        private void DrawZoomLabel(Rect bounds, Texture2D texture)
        {
            // ObjectPreview places the asset name and info five points above the bottom.
            GUIStyle style = "PreOverlayLabel";
            var caption = new GUIContent(texture.name + "\n" + GetInfoString().Replace("\n", "   "));
            float captionHeight = style.CalcHeight(caption, bounds.width);
            string zoom = $"{viewport.ZoomPercent:0.##}%";
            float height = style.CalcHeight(new GUIContent(zoom), bounds.width);
            float top = bounds.yMax - 5f - captionHeight - 2f - height;
            if (top >= 0)
                EditorGUI.DropShadowLabel(new Rect(0, top, bounds.width, height), zoom);
        }

        private void HandleInput(Rect bounds)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive, bounds);
            var evt = Event.current;
            bool inside = bounds.Contains(evt.mousePosition);
            EditorGUIUtility.AddCursorRect(bounds, MouseCursor.Pan, id);

            switch (evt.GetTypeForControl(id))
            {
                case EventType.ScrollWheel when inside && GUIUtility.hotControl == 0:
                    // viewport.ZoomAt(evt.mousePosition, evt.delta.y);
                    viewport.ZoomFromCenter(evt.delta.y);
                    break;
                case EventType.MouseDown when inside && (evt.button == 0 || evt.button == 2):
                    if (evt.clickCount == 2)
                        viewport.Fit();
                    else
                        GUIUtility.hotControl = id;
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    viewport.Pan(evt.delta);
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    break;
                default:
                    return;
            }

            evt.Use();
            HandleUtility.Repaint();
        }
    }
}
