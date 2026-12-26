using UnityEngine;

/// <summary>
/// 在环面画布上无重叠地顺序放置旋转矩形 cell。
/// UV 图：R/G = cell UV，B/A = 图章中心（相对这一格，[-1,2] 映射到 [0,1]，不做环面折返）。
/// </summary>
public static class CellUVPackBaker
{
    [System.Serializable]
    public class Settings
    {
        public int resolution = 128;
        public int maxHalfSize = 16;       // 最大图章半边（像素），完整边长约 2×
        public int minHalfSize = 8;       // 最小半边，更小才能填缝
        public float sizeStep = 0.68f;     // 每一档相对上一档的尺寸
        public Vector2 aspectRange = new Vector2(1f, 0.35f); // X=局部半宽倍率，Y=局部半高倍率
        public float angleRangeDeg = 180f;
        public int attemptsPerLevel = 1600;
        public int emptyProbeTries = 64;   // 随机找空像素的次数，失败再全图扫描
        public int seed = 17;
    }

    public struct Result
    {
        public Texture2D texture;
        public int stampCount;
        public float coverage;
    }

    public static Result Bake(Settings settings)
    {
        int res = Mathf.Clamp(settings.resolution, 64, 4096);
        // 半尺寸不超过 res/4，避免环面上同一枚章和自己重叠。
        int maxHalf = Mathf.Clamp(settings.maxHalfSize, 2, res / 4);
        int minHalf = Mathf.Clamp(settings.minHalfSize, 1, maxHalf);
        float sizeStep = Mathf.Clamp(settings.sizeStep, 0.5f, 0.95f);

        var rng = new System.Random(settings.seed);
        var occupied = new bool[res * res];
        var pixels = new Color[res * res];

        int placed = 0;
        int occupiedCount = 0;

        // 从大到小：先占大空位，缝再交给更小的章。
        for (float half = maxHalf; half >= minHalf; half *= sizeStep)
        {
            int attempts = settings.attemptsPerLevel;
            if (half < maxHalf * 0.4f)
                attempts *= 2;
            if (half < 8f)
                attempts *= 2;

            float hx0 = half;
            for (int i = 0; i < attempts; i++)
            {
                if (!TryFindEmpty(occupied, res, rng, settings.emptyProbeTries, out int cx, out int cy))
                    break;

                float sx = Mathf.Max(settings.aspectRange.x, 0.15f);
                float sy = Mathf.Max(settings.aspectRange.y, 0.15f);
                float hx = Mathf.Min(hx0 * sx, res * 0.25f);
                float hy = Mathf.Min(hx0 * sy, res * 0.25f);
                if (hx < minHalf && hy < minHalf)
                    continue;

                float angle = ((float)rng.NextDouble() * 2f - 1f) * settings.angleRangeDeg * Mathf.Deg2Rad;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                // 中心用像素中心 (cx+0.5, cy+0.5)，与 StampUv 采样一致。
                if (!CanPlace(occupied, res, cx + 0.5f, cy + 0.5f, cos, sin, hx, hy))
                    continue;

                occupiedCount += WriteStamp(occupied, pixels, res, cx + 0.5f, cy + 0.5f, cos, sin, hx, hy);
                placed++;
            }
        }

        // RGBAHalf + Point + Repeat：数据图，避免 8bit 量化，交界不要双线性。
        var tex = new Texture2D(res, res, TextureFormat.RGBAHalf, false, true)
        {
            name = "CellUVPacked",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
            anisoLevel = 0
        };
        tex.SetPixels(pixels);
        tex.Apply(false, false);

        return new Result
        {
            texture = tex,
            stampCount = placed,
            coverage = occupiedCount / (float)(res * res)
        };
    }

    // 先随机探空像素；连续失败再扫一遍，画布已满则返回 false。
    static bool TryFindEmpty(bool[] occupied, int res, System.Random rng, int tries, out int x, out int y)
    {
        for (int i = 0; i < tries; i++)
        {
            x = rng.Next(res);
            y = rng.Next(res);
            if (!occupied[y * res + x])
                return true;
        }

        int start = rng.Next(res * res);
        for (int i = 0; i < res * res; i++)
        {
            int idx = start + i;
            if (idx >= res * res) idx -= res * res;
            if (!occupied[idx])
            {
                x = idx % res;
                y = idx / res;
                return true;
            }
        }

        x = y = 0;
        return false;
    }

    // 图章覆盖到的每个像素（含环面 wrap）都不能已被占用。
    static bool CanPlace(bool[] occupied, int res, float cx, float cy, float cos, float sin, float hx, float hy)
    {
        GetAabb(cx, cy, cos, sin, hx, hy, out int x0, out int y0, out int x1, out int y1);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!StampUv(x, y, cx, cy, cos, sin, hx, hy, res, out _, out _))
                    continue;
                int px = Wrap(x, res);
                int py = Wrap(y, res);
                if (occupied[py * res + px])
                    return false;
            }
        }

        return true;
    }

    static int WriteStamp(bool[] occupied, Color[] pixels, int res, float cx, float cy, float cos, float sin, float hx, float hy)
    {
        int written = 0;
        float invRes = 1f / res;

        GetAabb(cx, cy, cos, sin, hx, hy, out int x0, out int y0, out int x1, out int y1);
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (!StampUv(x, y, cx, cy, cos, sin, hx, hy, res, out float u, out float v))
                    continue;
                int px = Wrap(x, res);
                int py = Wrap(y, res);
                int idx = py * res + px;
                if (occupied[idx])
                    continue;
                occupied[idx] = true;
                // 中心相对「这一格」[0,1]，不折回环面。从左边绕进来的像素中心在本格右侧外（+1），从右边绕进来则在左侧外（-1）。
                float centerLocalU = (cx - (x - px)) * invRes;
                float centerLocalV = (cy - (y - py)) * invRes;
                pixels[idx] = new Color(u, v, EncodeCenter(centerLocalU), EncodeCenter(centerLocalV));
                written++;
            }
        }

        return written;
    }

    // 旋转矩形在未 wrap 平面上的 AABB，光栅化时再 Wrap 到画布。
    static void GetAabb(float cx, float cy, float cos, float sin, float hx, float hy, out int x0, out int y0, out int x1, out int y1)
    {
        float extX = hx * Mathf.Abs(cos) + hy * Mathf.Abs(sin);
        float extY = hx * Mathf.Abs(sin) + hy * Mathf.Abs(cos);
        x0 = Mathf.FloorToInt(cx - extX - 1f);
        y0 = Mathf.FloorToInt(cy - extY - 1f);
        x1 = Mathf.CeilToInt(cx + extX + 1f);
        y1 = Mathf.CeilToInt(cy + extY + 1f);
    }

    // 像素是否落在旋转矩形内；是则输出章内 UV。位移按环面折到 [-res/2, res/2]。
    static bool StampUv(int x, int y, float cx, float cy, float cos, float sin, float hx, float hy, int res, out float u, out float v)
    {
        float dx = x + 0.5f - cx;
        float dy = y + 0.5f - cy;
        dx -= res * Mathf.Round(dx / res);
        dy -= res * Mathf.Round(dy / res);

        // R(-θ)(p-c)，再映射到 [0,1]²
        float lx = dx * cos + dy * sin;
        float ly = -dx * sin + dy * cos;
        u = lx / (2f * hx) + 0.5f;
        v = ly / (2f * hy) + 0.5f;
        return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
    }

    static int Wrap(int x, int res)
    {
        x %= res;
        if (x < 0) x += res;
        return x;
    }

    // 半尺寸最大约 res/4，跨边只会偏出一格，中心大约落在 (-1, 2)。压进 [0,1]；Shader 用 ba*3-1 还原。
    static float EncodeCenter(float centerLocal)
    {
        return Mathf.Clamp01((centerLocal + 1f) / 3f);
    }
}
