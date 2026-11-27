using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Flurry
{
    static class Rand
    {
        static readonly Random r = new Random();
        public static float F() { return (float)r.NextDouble(); }
        public static float Range(float a, float b) { return a + (b - a) * (float)r.NextDouble(); }
        public static int Int(int n) { return r.Next(n); }
    }

    static class M
    {
        public static float Clamp(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
        public static float Clamp01(float v) { return Clamp(v, 0f, 1f); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        public const float Tau = 6.2831853f;
    }

    /// <summary>Smooth 1D value noise in roughly [-1, 1].</summary>
    static class Noise
    {
        static readonly float[] table = BuildTable();

        static float[] BuildTable()
        {
            var rr = new Random(1234);
            var p = new float[256];
            for (int i = 0; i < 256; i++) p[i] = (float)rr.NextDouble() * 2f - 1f;
            return p;
        }

        public static float N1(float x)
        {
            int i = (int)Math.Floor(x);
            float f = x - i;
            float u = f * f * (3f - 2f * f);
            float a = table[i & 255], b = table[(i + 1) & 255];
            return a + (b - a) * u;
        }

        public static float Fbm(float x)
        {
            return N1(x) * 0.6f + N1(x * 2.13f + 17f) * 0.3f + N1(x * 4.7f + 51f) * 0.1f;
        }
    }

    /// <summary>Global wind shared by every monitor so the weather is consistent.</summary>
    class Wind
    {
        public float Value; // px/s at 96 DPI
        float t;

        public void Update(float dt, Settings s)
        {
            t += dt;
            float baseWind = (s.Wind - 50) / 50f * 70f;
            float gust = Noise.Fbm(t * 0.13f) * (s.Gusts / 100f) * 110f;
            Value = baseWind + gust;
        }
    }

    class MouseInfo
    {
        public float X, Y, Vx, Vy;
        public bool Valid;
        public bool Ctrl;   // Ctrl held: Ctrl+click grabs a snowball
        public bool Button; // left mouse button held
    }

    static class Art
    {
        public static Color[] Palette(int i)
        {
            switch (i)
            {
                case 1: // warm white
                    return new[] { Color.FromArgb(255, 208, 145), Color.FromArgb(255, 196, 120) };
                case 2: // icy
                    return new[] { Color.FromArgb(140, 205, 255), Color.FromArgb(235, 245, 255), Color.FromArgb(70, 135, 255) };
                case 3: // red & green
                    return new[] { Color.FromArgb(235, 40, 45), Color.FromArgb(40, 190, 80), Color.FromArgb(250, 248, 235) };
                default: // classic multicolour
                    return new[] {
                        Color.FromArgb(235, 45, 45), Color.FromArgb(40, 190, 80), Color.FromArgb(50, 120, 245),
                        Color.FromArgb(255, 185, 30), Color.FromArgb(210, 70, 210)
                    };
            }
        }

        public const int GlowLevels = 8;
        static readonly Dictionary<int, Bitmap[]> glowCache = new Dictionary<int, Bitmap[]>();

        /// <summary>Soft radial glow sprites in a few brightness levels (cheaper than per-draw alpha).</summary>
        public static Bitmap[] Glow(Color c)
        {
            Bitmap[] arr;
            if (glowCache.TryGetValue(c.ToArgb(), out arr)) return arr;
            arr = new Bitmap[GlowLevels];
            const int sz = 64;
            for (int lv = 0; lv < GlowLevels; lv++)
            {
                var b = new Bitmap(sz, sz, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(b))
                using (var path = new GraphicsPath())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    path.AddEllipse(0, 0, sz, sz);
                    using (var pb = new PathGradientBrush(path))
                    {
                        int a = 20 + lv * 20;
                        pb.CenterColor = Color.FromArgb(a, c);
                        pb.SurroundColors = new[] { Color.FromArgb(0, c) };
                        g.FillPath(pb, path);
                    }
                }
                arr[lv] = b;
            }
            glowCache[c.ToArgb()] = arr;
            return arr;
        }

        public static Color Lerp(Color a, Color b, float t)
        {
            t = M.Clamp01(t);
            return Color.FromArgb(
                (int)M.Lerp(a.A, b.A, t), (int)M.Lerp(a.R, b.R, t),
                (int)M.Lerp(a.G, b.G, t), (int)M.Lerp(a.B, b.B, t));
        }

        public static Color Dim(Color c, float k)
        {
            return Color.FromArgb(c.A, (int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
        }

        static readonly Dictionary<long, Sprite[]> glowSized = new Dictionary<long, Sprite[]>();

        /// <summary>Glow sprites pre-scaled to an exact size, for fast unscaled drawing.</summary>
        public static Sprite[] GlowSized(Color c, int size)
        {
            size = Math.Max(4, Math.Min(256, size));
            long key = ((long)c.ToArgb() << 16) | (uint)size;
            Sprite[] arr;
            if (glowSized.TryGetValue(key, out arr)) return arr;
            var src = Glow(c);
            arr = new Sprite[GlowLevels];
            for (int lv = 0; lv < GlowLevels; lv++)
            {
                var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                b.SetResolution(96, 96);
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(src[lv], new Rectangle(0, 0, size, size));
                }
                arr[lv] = new Sprite(b);
                b.Dispose();
            }
            glowSized[key] = arr;
            return arr;
        }

        public static void DrawGlow(Canvas c, Sprite[] glow, float cx, float cy, float bright)
        {
            int lv = (int)(M.Clamp01(bright) * (GlowLevels - 0.01f));
            var b = glow[lv];
            c.Blit(b, (int)(cx - b.W / 2f), (int)(cy - b.H / 2f));
        }
    }
}
