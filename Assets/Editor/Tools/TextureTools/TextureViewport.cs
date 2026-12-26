using UnityEngine;

namespace TextureTools
{
    // Positions are in IMGUI points. Zoom is measured in physical pixels per texel.
    internal sealed class TextureViewport
    {
        private const float MinLongEdgePixels = 256f;
        private const float MaxZoom = 64f;

        private Vector2 viewSize;
        private Vector2 textureSize;
        private Vector2 offset;
        private float pixelsPerPoint = 1f;
        private float zoom = 1f;
        private bool autoFit = true;

        public float ZoomPercent => zoom * 100f;
        private float FitZoom => pixelsPerPoint * Mathf.Min(viewSize.x / textureSize.x, viewSize.y / textureSize.y);
        private float MinZoom => Mathf.Min(FitZoom, 1f, MinLongEdgePixels / Mathf.Max(textureSize.x, textureSize.y));
        private Vector2 ImageSize => textureSize * (zoom / pixelsPerPoint);

        public Rect ImageRect
        {
            get
            {
                Vector2 size = ImageSize;
                return new Rect((viewSize - size) * 0.5f + offset, size);
            }
        }

        public void UpdateBounds(Vector2 view, Vector2 texture, float pixelDensity)
        {
            viewSize = view;
            textureSize = texture;
            pixelsPerPoint = pixelDensity;
            if (autoFit)
                Fit();
            else
            {
                zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
                ClampOffset();
            }
        }

        public void Fit()
        {
            autoFit = true;
            offset = Vector2.zero;
            zoom = Mathf.Min(FitZoom, MaxZoom);
        }

        public void ActualSize()
        {
            autoFit = false;
            offset = Vector2.zero;
            zoom = 1f;
        }

        // 旧版：以鼠标位置为中心缩放。
        // public void ZoomAt(Vector2 cursor, float wheelDelta)
        // {
        //     float next = Mathf.Clamp(zoom * Mathf.Pow(1.1f, -wheelDelta), MinZoom, MaxZoom);
        //     // Stop once when crossing 1:1. The next scroll event can move past it.
        //     if ((zoom < 1f && next > 1f) || (zoom > 1f && next < 1f))
        //         next = 1f;
        //     if (next == zoom)
        //         return;
        //
        //     // Keep the texel under the cursor stationary while zooming.
        //     offset += (cursor - ImageRect.center) * (1f - next / zoom);
        //     zoom = next;
        //     autoFit = false;
        //     ClampOffset();
        // }

        public void ZoomFromCenter(float wheelDelta)
        {
            float next = Mathf.Clamp(zoom * Mathf.Pow(1.1f, -wheelDelta), MinZoom, MaxZoom);
            // Stop once when crossing 1:1. The next scroll event can move past it.
            if ((zoom < 1f && next > 1f) || (zoom > 1f && next < 1f))
                next = 1f;
            if (next == zoom)
                return;

            // Scale the pan offset to keep the same texel at the viewport center.
            offset *= next / zoom;
            zoom = next;
            autoFit = false;
            ClampOffset();
        }

        public void Pan(Vector2 delta)
        {
            autoFit = false;
            offset += delta;
            ClampOffset();
        }

        private void ClampOffset()
        {
            // Keep at least a small part of the image within reach.
            Vector2 size = ImageSize;
            Vector2 margin = Vector2.Min(Vector2.Min(size, viewSize) * 0.5f, Vector2.one * 16f);
            Vector2 limit = (viewSize + size) * 0.5f - margin;
            offset = Vector2.Max(-limit, Vector2.Min(limit, offset));
        }
    }
}
