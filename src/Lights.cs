using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Flurry
{
    /// <summary>A string of holiday lights draped in scallops across the top of a monitor.</summary>
    class LightString
    {
        class Bulb
        {
            public int Seg, Idx, Color;
            public float T, X, Y, A, W;
        }

        readonly List<Bulb> bulbs = new List<Bulb>();
        float[] anchors = new float[0];
        float y0, sag, k;
        float time;
        Color[] palette;
        Sprite[][] glows;
        int style;

        /// <summary>Lowest point the lights (with glow and swing) can reach, for dirty tracking.</summary>
        public float Bottom { get { return y0 + 2f * sag + 50f * k; } }

        public void Build(int w, float top, float scale, Settings s)
        {
            k = scale * (0.8f + 0.2f * s.SceneSize / 100f);
            float span = 250f * k;
            sag = 24f * k;
            y0 = top + 3f * k;
            style = s.LightStyle;
            palette = Art.Palette(s.Palette);
            glows = new Sprite[palette.Length][];
            int glowPx = (int)Math.Round((style == 1 ? 30f : 44f) * k);
            for (int i = 0; i < palette.Length; i++) glows[i] = Art.GlowSized(palette[i], glowPx);

            int nAnch = (int)Math.Ceiling(w / span) + 2;
            anchors = new float[nAnch];
            float start = -(nAnch * span - span - w) / 2f;
            for (int i = 0; i < nAnch; i++) anchors[i] = start + i * span;

            bulbs.Clear();
            int per = Math.Max(3, (int)Math.Round(span / ((style == 1 ? 30f : 40f) * k)));
            int idx = 0;
            for (int seg = 0; seg < nAnch - 1; seg++)
                for (int j = 0; j < per; j++)
                {
                    var b = new Bulb();
                    b.Seg = seg; b.T = (j + 0.5f) / per; b.Idx = idx; b.Color = idx % palette.Length;
                    bulbs.Add(b);
                    idx++;
                }
        }

        void Curve(int seg, out PointF p0, out PointF p1, out PointF p2)
        {
            float xa = anchors[seg], xb = anchors[seg + 1];
            // The wire is pushed sideways by the wind and breathes a little.
            float shift = M.Clamp(windNow * 0.25f + Noise.N1(time * 0.4f + seg * 3.1f) * 6f, -40f, 40f) * k;
            float sagNow = sag * (1f - Math.Min(0.25f, Math.Abs(windNow) / 400f));
            p0 = new PointF(xa, y0);
            p1 = new PointF((xa + xb) / 2f + shift, y0 + 2f * sagNow);
            p2 = new PointF(xb, y0);
        }

        float windNow;

        public void Update(float dt, float t, float wind, MouseInfo m, float ox, float oy, bool interact)
        {
            time = t; windNow = wind;
            float mx = m.X - ox, my = m.Y - oy;
            bool mouse = m.Valid && interact && Math.Abs(m.Vx) > 40f;
            float target = M.Clamp(wind * 0.004f, -0.5f, 0.5f);

            foreach (var b in bulbs)
            {
                PointF p0, p1, p2;
                Curve(b.Seg, out p0, out p1, out p2);
                float u = b.T, iu = 1 - u;
                b.X = iu * iu * p0.X + 2 * iu * u * p1.X + u * u * p2.X;
                b.Y = iu * iu * p0.Y + 2 * iu * u * p1.Y + u * u * p2.Y;

                // Each bulb is a damped pendulum hanging from the wire.
                float jitter = Noise.N1(t * 0.7f + b.Idx * 1.7f) * 0.08f;
                float acc = -40f * (b.A - target - jitter) - 4f * b.W;
                if (mouse)
                {
                    float dx = b.X - mx, dy = (b.Y + 8 * k) - my;
                    if (dx * dx + dy * dy < 18 * k * 18 * k) b.W += m.Vx * 0.004f / k;
                }
                b.W = M.Clamp(b.W + acc * dt, -12f, 12f);
                b.A = M.Clamp(b.A + b.W * dt, -1.2f, 1.2f);
            }
        }

        static float Bright(float t, int anim, int idx, int color, float x, float k)
        {
            switch (anim)
            {
                case 1: // twinkle: each bulb drifts in brightness on its own
                    return 0.45f + 0.55f * M.Clamp01(Noise.N1(t * 0.9f + idx * 7.31f) * 1.3f + 0.45f);
                case 2: // chase in groups of three (well under 3 flashes per second)
                {
                    float c = (float)Math.Cos(M.Tau * (t * 0.7f - (idx % 3) / 3f));
                    float v = 0.5f + 0.5f * c;
                    return 0.2f + 0.8f * v * v;
                }
                case 3: // waves of brightness travelling along the string
                    return 0.3f + 0.7f * (0.5f + 0.5f * (float)Math.Sin(x / (180f * k) - t * 1.6f));
                case 4: // slow fade, one colour at a time
                    return 0.3f + 0.7f * (0.5f + 0.5f * (float)Math.Sin(t * 0.8f + color * 2.1f));
                default:
                    return 1f;
            }
        }

        public void Draw(Canvas cv, int anim, bool reducedMotion)
        {
            if (reducedMotion) anim = 0;

            using (var wire = new Pen(Color.FromArgb(255, 30, 62, 36), 1.6f * k))
            {
                var wg = cv.Gdi;
                for (int seg = 0; seg < anchors.Length - 1; seg++)
                {
                    PointF p0, p1, p2;
                    Curve(seg, out p0, out p1, out p2);
                    var c1 = new PointF(p0.X + 2f / 3f * (p1.X - p0.X), p0.Y + 2f / 3f * (p1.Y - p0.Y));
                    var c2 = new PointF(p2.X + 2f / 3f * (p1.X - p2.X), p2.Y + 2f / 3f * (p1.Y - p2.Y));
                    wg.DrawBezier(wire, p0, c1, c2, p2);
                }
            }

            float bodyOff = style == 2 ? 9f : (style == 1 ? 7.5f : 10f);

            // Glows first so neighbouring bulbs sit on top of each other's light.
            var brights = new float[bulbs.Count];
            for (int i = 0; i < bulbs.Count; i++)
            {
                var b = bulbs[i];
                float br = Bright(time, anim, b.Idx, b.Color, b.X, k);
                brights[i] = br;
                float cx = b.X + (float)Math.Sin(b.A) * bodyOff * k;
                float cy = b.Y + (float)Math.Cos(b.A) * bodyOff * k;
                Art.DrawGlow(cv, glows[b.Color], cx, cy, br);
            }

            var g = cv.Gdi;

            using (var socket = new SolidBrush(Color.FromArgb(255, 28, 58, 34)))
            {
                for (int i = 0; i < bulbs.Count; i++)
                {
                    var b = bulbs[i];
                    float br = brights[i];
                    var c = palette[b.Color];
                    var fill = Art.Lerp(Art.Dim(c, 0.35f), c, br);
                    g.TranslateTransform(b.X, b.Y);
                    g.RotateTransform(-b.A * 57.2958f);
                    g.FillRectangle(socket, -2.2f * k, -1f * k, 4.4f * k, 5f * k);
                    RectangleF body;
                    if (style == 1) body = new RectangleF(-2.6f * k, 3.5f * k, 5.2f * k, 9f * k);
                    else if (style == 2) body = new RectangleF(-5f * k, 3.8f * k, 10f * k, 10f * k);
                    else body = new RectangleF(-4f * k, 3.5f * k, 8f * k, 13f * k);
                    using (var bb = new SolidBrush(fill)) g.FillEllipse(bb, body);
                    using (var hb = new SolidBrush(Color.FromArgb((int)(140 * br), 255, 255, 255)))
                        g.FillEllipse(hb, body.X + body.Width * 0.22f, body.Y + body.Height * 0.18f,
                            body.Width * 0.28f, body.Height * 0.3f);
                    g.ResetTransform();
                }
            }
        }
    }
}
