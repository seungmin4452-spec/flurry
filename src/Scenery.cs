using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Flurry
{
    /// <summary>Little trees and snowmen standing in the drift, always in the same spots per monitor.</summary>
    class Scenery
    {
        class Item
        {
            public float X, S;
            public bool Tree, FaceRight;
            public int Seed;
            public Sprite Cache; // the static art, drawn once
        }

        readonly List<Item> items = new List<Item>();
        Color[] palette;

        public void Build(int w, float scale, Settings s, int monitorIndex)
        {
            items.Clear();
            palette = Art.Palette(s.Palette);

            var r = new Random(4242 + monitorIndex * 131);
            float k = scale * s.SceneSize / 100f;
            int trees = Math.Max(2, (int)(w / (560f * k)));
            float slot = w / (float)trees;
            var tx = new List<float>();
            for (int i = 0; i < trees; i++)
            {
                float x = slot * (i + 0.5f) + (float)(r.NextDouble() - 0.5) * slot * 0.5f;
                tx.Add(x);
                var it = new Item();
                it.X = x; it.Tree = true; it.S = k * (0.8f + 0.4f * (float)r.NextDouble()); it.Seed = r.Next(1000);
                items.Add(it);
            }
            for (int i = 0; i < trees - 1; i++)
            {
                if (i > 0 && r.NextDouble() < 0.4) continue;
                var it = new Item();
                float mid = (tx[i] + tx[i + 1]) / 2f;
                it.X = mid + (float)(r.NextDouble() - 0.5) * (tx[i + 1] - tx[i]) * 0.3f;
                it.FaceRight = (tx[i + 1] - it.X) < (it.X - tx[i]); // look at the nearer tree
                it.S = k * (0.85f + 0.3f * (float)r.NextDouble());
                items.Add(it);
            }
        }

        // Cached art is drawn around a local origin: (Pad, Pad + 80k) is the item's foot.
        const int Pad = 4;

        public void Draw(Canvas cv, float ground, float t, bool animate)
        {
            foreach (var it in items)
            {
                float k = it.S;
                int cw = (int)Math.Ceiling(70f * k) + Pad * 2;
                int ch = (int)Math.Ceiling(84f * k) + Pad * 2;
                float footX = cw / 2f, footY = ch - Pad - 3f * k;
                if (it.Cache == null)
                {
                    using (var bmp = new Bitmap(cw, ch, PixelFormat.Format32bppPArgb))
                    {
                        using (var cg = Graphics.FromImage(bmp))
                        {
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            if (it.Tree) DrawTreeStatic(cg, footX, footY, k);
                            else DrawSnowman(cg, footX, footY, k, it.FaceRight);
                        }
                        it.Cache = new Sprite(bmp);
                    }
                }
                float left = it.X - footX, top = ground - footY;
                cv.Blit(it.Cache, (int)left, (int)top);
                if (it.Tree) DrawTreeLights(cv, (int)left + footX, (int)top + footY, k, t, it.Seed, animate);
            }
        }

        void DrawTreeStatic(Graphics g, float x, float ground, float k)
        {
            using (var trunk = new SolidBrush(Color.FromArgb(255, 96, 62, 36)))
                g.FillRectangle(trunk, x - 3f * k, ground - 8f * k, 6f * k, 9f * k);

            float[] yb = { ground - 5f * k, ground - 24f * k, ground - 42f * k };
            float[] yt = { ground - 34f * k, ground - 52f * k, ground - 68f * k };
            float[] tw = { 44f * k, 34f * k, 24f * k };

            using (var green = new SolidBrush(Color.FromArgb(255, 30, 108, 60)))
            using (var edge = new Pen(Color.FromArgb(255, 18, 66, 38), Math.Max(1f, k)))
            using (var snow = new SolidBrush(Color.FromArgb(255, 246, 250, 255)))
            {
                for (int i = 0; i < 3; i++)
                {
                    var tri = new[] {
                        new PointF(x - tw[i] / 2, yb[i]), new PointF(x, yt[i]), new PointF(x + tw[i] / 2, yb[i])
                    };
                    g.FillPolygon(green, tri);
                    g.DrawPolygon(edge, tri);
                    // Snow resting on the branches.
                    float capY = yt[i] + (yb[i] - yt[i]) * 0.38f;
                    float capW = tw[i] * 0.19f;
                    g.FillPolygon(snow, new[] {
                        new PointF(x - capW, capY), new PointF(x, yt[i] + 0.5f), new PointF(x + capW, capY),
                        new PointF(x + capW * 0.4f, capY - 1.5f * k), new PointF(x - capW * 0.3f, capY + 1f * k)
                    });
                    g.FillEllipse(snow, x - tw[i] / 2 + 1f * k, yb[i] - 2f * k, tw[i] * 0.4f, 3f * k);
                    g.FillEllipse(snow, x + tw[i] * 0.08f, yb[i] - 2.2f * k, tw[i] * 0.4f, 3f * k);
                }
            }

            // Star on top.
            var star = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI / 5;
                float rr = (i % 2 == 0 ? 5.5f : 2.4f) * k;
                star[i] = new PointF(x + (float)Math.Cos(a) * rr, ground - 69f * k + (float)Math.Sin(a) * rr);
            }
            using (var gold = new SolidBrush(Color.FromArgb(255, 255, 208, 60)))
                g.FillPolygon(gold, star);
        }

        void DrawTreeLights(Canvas cv, float x, float ground, float k, float t, int seed, bool animate)
        {
            float[] yb = { ground - 5f * k, ground - 24f * k, ground - 42f * k };
            float[] yt = { ground - 34f * k, ground - 52f * k, ground - 68f * k };
            float[] tw = { 44f * k, 34f * k, 24f * k };
            int glowPx = (int)Math.Round(16f * k);
            var dots = new List<KeyValuePair<PointF, Color>>();
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    float px = x + (j - 1) * tw[i] * 0.27f;
                    float py = yb[i] - (yb[i] - yt[i]) * (0.22f + 0.1f * (j % 2));
                    int ci = (seed + i * 3 + j) % palette.Length;
                    float br = animate ? 0.4f + 0.6f * M.Clamp01(Noise.N1(t * 1.1f + seed + i * 3 + j * 1.3f) + 0.5f) : 1f;
                    Art.DrawGlow(cv, Art.GlowSized(palette[ci], glowPx), px, py, br);
                    dots.Add(new KeyValuePair<PointF, Color>(new PointF(px, py),
                        Art.Lerp(Art.Dim(palette[ci], 0.4f), palette[ci], br)));
                }
            var g = cv.Gdi; // GDI+ after all of this tree's blits: one flush per tree, not per bulb
            foreach (var d in dots)
                using (var b = new SolidBrush(d.Value))
                    g.FillEllipse(b, d.Key.X - 1.6f * k, d.Key.Y - 1.6f * k, 3.2f * k, 3.2f * k);
        }

        void DrawSnowman(Graphics g, float x, float ground, float k, bool faceRight)
        {
            float dir = faceRight ? 1f : -1f;
            float r1 = 12f * k, r2 = 9f * k, r3 = 6.5f * k;
            float c1 = ground - r1 * 0.8f;
            float c2 = c1 - r1 - r2 * 0.6f;
            float c3 = c2 - r2 - r3 * 0.7f;

            using (var stick = new Pen(Color.FromArgb(255, 92, 60, 34), 1.4f * k))
            {
                stick.StartCap = stick.EndCap = LineCap.Round;
                g.DrawLine(stick, x - r2 * 0.8f, c2 - 1 * k, x - r2 * 2.0f, c2 - r2 * 0.9f);
                g.DrawLine(stick, x + r2 * 0.8f, c2 - 1 * k, x + r2 * 2.0f, c2 - r2 * 0.7f);
            }

            using (var body = new SolidBrush(Color.FromArgb(255, 250, 252, 255)))
            using (var outline = new Pen(Color.FromArgb(255, 160, 178, 200), Math.Max(1f, k)))
            {
                g.FillEllipse(body, x - r1, c1 - r1, 2 * r1, 2 * r1); g.DrawEllipse(outline, x - r1, c1 - r1, 2 * r1, 2 * r1);
                g.FillEllipse(body, x - r2, c2 - r2, 2 * r2, 2 * r2); g.DrawEllipse(outline, x - r2, c2 - r2, 2 * r2, 2 * r2);
                g.FillEllipse(body, x - r3, c3 - r3, 2 * r3, 2 * r3); g.DrawEllipse(outline, x - r3, c3 - r3, 2 * r3, 2 * r3);
            }

            using (var coal = new SolidBrush(Color.FromArgb(255, 30, 30, 36)))
            {
                g.FillEllipse(coal, x + dir * 1.2f * k - 2.6f * k - 0.9f * k, c3 - 2f * k, 1.8f * k, 1.8f * k);
                g.FillEllipse(coal, x + dir * 1.2f * k + 2.6f * k - 0.9f * k, c3 - 2f * k, 1.8f * k, 1.8f * k);
                g.FillEllipse(coal, x - 1f * k, c2 - 3f * k, 2f * k, 2f * k);
                g.FillEllipse(coal, x - 1f * k, c2 + 2f * k, 2f * k, 2f * k);
                // Top hat.
                g.FillRectangle(coal, x - r3 * 1.15f, c3 - r3 * 0.85f, r3 * 2.3f, 1.6f * k);
                g.FillRectangle(coal, x - r3 * 0.7f, c3 - r3 * 0.85f - 7f * k, r3 * 1.4f, 7f * k);
            }
            using (var red = new SolidBrush(Color.FromArgb(255, 205, 40, 45)))
            {
                g.FillRectangle(red, x - r3 * 0.7f, c3 - r3 * 0.85f - 2.6f * k, r3 * 1.4f, 1.4f * k);
                // Scarf with a tail blowing behind.
                g.FillRectangle(red, x - r3 * 1.05f, c3 + r3 * 0.62f, r3 * 2.1f, 2.6f * k);
                g.FillRectangle(red, x - dir * r3 * 0.5f - 1.3f * k, c3 + r3 * 0.62f, 2.6f * k, 7f * k);
            }
            using (var carrot = new SolidBrush(Color.FromArgb(255, 240, 128, 30)))
                g.FillPolygon(carrot, new[] {
                    new PointF(x + dir * 1.5f * k, c3 - 0.2f * k),
                    new PointF(x + dir * 8f * k, c3 + 0.8f * k),
                    new PointF(x + dir * 1.5f * k, c3 + 1.8f * k)
                });
        }
    }
}
