using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Flurry
{
    /// <summary>
    /// Snow pile along the ground line, stored as a height per narrow column.
    /// Snow builds up from landing flakes, slumps when too steep, is pushed by the
    /// wind and slowly melts, with melting speeding up as the pile nears its limit.
    /// </summary>
    class Drift
    {
        public readonly float[] H;
        public readonly float Cw;
        readonly int n;
        readonly float width;
        readonly float[] tmp;
        PointF[] poly;
        static readonly float[] Kernel = { 1f / 9, 2f / 9, 3f / 9, 2f / 9, 1f / 9 };

        public Drift(int width, float scale)
        {
            this.width = width;
            Cw = Math.Max(2f, (float)Math.Round(3f * scale));
            n = (int)Math.Ceiling(width / Cw) + 1;
            H = new float[n];
            tmp = new float[n];
            poly = new PointF[n * 2];
        }

        public float HeightAt(float x)
        {
            float fi = x / Cw;
            int i = (int)Math.Floor(fi);
            if (i < 0 || i >= n) return 0;
            if (i == n - 1) return H[i];
            return H[i] + (H[i + 1] - H[i]) * (fi - i);
        }

        public void Add(float x, float volume)
        {
            int c = (int)(x / Cw);
            float hh = volume / Cw;
            for (int k = -2; k <= 2; k++)
            {
                int i = c + k;
                if (i >= 0 && i < n) H[i] += hh * Kernel[k + 2];
            }
        }

        /// <summary>Removes up to `thickness` of snow from the columns within halfW of x. Returns removed area.</summary>
        public float Take(float x, float halfW, float thickness)
        {
            float removed = 0;
            int i0 = Math.Max(0, (int)((x - halfW) / Cw));
            int i1 = Math.Min(n - 1, (int)((x + halfW) / Cw) + 1);
            for (int i = i0; i <= i1; i++)
            {
                if (Math.Abs(i * Cw - x) > halfW) continue;
                float t = Math.Min(H[i], thickness);
                H[i] -= t;
                removed += t * Cw;
            }
            return removed;
        }

        public void Clear() { Array.Clear(H, 0, n); }

        public void Update(float dt, float t, float maxH, float wind, float scale)
        {
            // Slump: no step between neighbours steeper than ~40 degrees.
            float maxStep = Cw * 0.8f;
            for (int it = 0; it < 3; it++)
                for (int i = 0; i < n - 1; i++)
                {
                    float d = H[i] - H[i + 1];
                    float ad = Math.Abs(d);
                    if (ad <= maxStep) continue;
                    float mv = (ad - maxStep) * 0.3f;
                    if (d > 0) { H[i] -= mv; H[i + 1] += mv; }
                    else { H[i] += mv; H[i + 1] -= mv; }
                }

            // Wind sculpting: move a little snow downwind, unevenly, so ripples form and wander.
            float rate = Math.Min(1f, Math.Abs(wind) / 70f) * 0.035f * dt;
            if (rate > 0)
            {
                int dir = wind > 0 ? 1 : -1;
                Array.Copy(H, tmp, n);
                for (int i = 0; i < n; i++)
                {
                    float lump = 0.25f + 0.75f * (0.5f + 0.5f * Noise.N1(i * 0.045f - t * 0.08f * dir));
                    float mv = tmp[i] * rate * lump;
                    int j = i + dir;
                    H[i] -= mv;
                    if (j >= 0 && j < n) H[j] += mv; // off the edge: blown away
                }
            }

            // Melt: a slow constant rate plus a strong term near the limit, so the pile settles below it.
            for (int i = 0; i < n; i++)
            {
                float f = maxH > 0 ? H[i] / maxH : 10f;
                float m = (0.04f * scale + 1.6f * scale * f * f * f * f) * dt;
                float h = H[i] - m;
                if (h < 0) h = 0;
                if (h > maxH * 1.15f) h = maxH * 1.15f;
                H[i] = h;
            }
        }

        /// <summary>Removes snow inside a circle (the mouse sweeping). Returns removed area in px^2.</summary>
        public float Carve(float cx, float cy, float R, float ground)
        {
            float removed = 0;
            int i0 = Math.Max(0, (int)((cx - R) / Cw));
            int i1 = Math.Min(n - 1, (int)((cx + R) / Cw) + 1);
            for (int i = i0; i <= i1; i++)
            {
                float dx = i * Cw - cx;
                if (dx * dx >= R * R) continue;
                float d = (float)Math.Sqrt(R * R - dx * dx);
                float top = ground - H[i];
                if (cy - d < ground && cy + d > top)
                {
                    float nh = Math.Max(0f, ground - (cy + d));
                    if (nh < H[i]) { removed += (H[i] - nh) * Cw; H[i] = nh; }
                }
            }
            return removed;
        }

        float Smoothed(int i)
        {
            float a = H[i > 0 ? i - 1 : i], b = H[i], c = H[i < n - 1 ? i + 1 : i];
            return (a + 2 * b + c) * 0.25f;
        }

        public void Draw(Graphics g, float ground, float scale)
        {
            Draw(g, ground, scale, 0f);
        }

        /// <summary>Draws with column 0 at x = left (used for ledges on windows).</summary>
        public void Draw(Graphics g, float ground, float scale, float left)
        {
            float maxh = 0;
            for (int i = 0; i < n; i++) if (H[i] > maxh) maxh = H[i];
            if (maxh < 0.4f) return;

            float lipMax = 4f * scale;
            for (int i = 0; i < n; i++)
            {
                float h = Smoothed(i);
                float x = left + Math.Min(i * Cw, width);
                poly[i] = new PointF(x, ground - h);
                // A small lip of snow hanging over the edge of the taskbar.
                poly[2 * n - 1 - i] = new PointF(x, ground + Math.Min(h * 0.16f, lipMax));
            }

            var rect = new RectangleF(0, ground - maxh - 1, 10, maxh + lipMax + 3);
            using (var br = new LinearGradientBrush(rect, Color.FromArgb(255, 255, 255, 255),
                       Color.FromArgb(255, 212, 225, 242), LinearGradientMode.Vertical))
            {
                br.WrapMode = WrapMode.TileFlipXY;
                g.FillPolygon(br, poly);
            }

            // Thin edge on the surface so the drift reads against white windows.
            using (var pen = new Pen(Color.FromArgb(80, 110, 135, 170), Math.Max(1f, scale)))
            {
                int start = -1;
                for (int i = 0; i <= n; i++)
                {
                    bool on = i < n && H[i] > 0.6f;
                    if (on && start < 0) start = i;
                    if (!on && start >= 0)
                    {
                        if (i - start >= 2)
                        {
                            var seg = new PointF[i - start];
                            Array.Copy(poly, start, seg, 0, seg.Length);
                            g.DrawLines(pen, seg);
                        }
                        start = -1;
                    }
                }
            }
        }
    }
}
