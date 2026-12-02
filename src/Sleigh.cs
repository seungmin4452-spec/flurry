using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Flurry
{
    /// <summary>
    /// Santa in his sleigh, pulled by three reindeer with Rudolph (red nose) in front. Every so often
    /// the team flies across the upper part of the screen on a gentle wave, tilting along its path
    /// and leaving a trail of twinkling sparkles. Coordinates are overlay-local.
    /// </summary>
    class Sleigh
    {
        class Glint { public float X, Y, Vx, Vy, Life, Max, R; }

        public bool Active { get { return flying || glints.Count > 0; } }
        bool flying, held;
        float holdDx, holdDy;
        float x, baseY, amp, waves, phase, t, angle, y;
        int dir = 1, w;
        float k;
        readonly float scale;
        readonly List<Glint> glints = new List<Glint>();
        float glintAcc;
        const float Speed = 240f; // DIP/s

        public Sleigh(float scale) { this.scale = scale; }

        public void Start(int w, int h, float topY, float k)
        {
            this.w = w;
            this.k = k;
            dir = Rand.F() < 0.5f ? 1 : -1;
            x = dir > 0 ? -150f * k : w + 150f * k;
            float room = Math.Max(80f * k, h * 0.45f - topY);
            baseY = topY + 70f * k + Rand.Range(0.05f, 0.4f) * room;
            amp = Rand.Range(0.15f, 0.35f) * room * 0.5f;
            waves = Rand.Range(0.6f, 1.5f);
            phase = Rand.Range(0, M.Tau);
            y = PathY(x);
            flying = true;
            held = false;
        }

        public void Stop() { flying = false; held = false; glints.Clear(); }

        /// <summary>True while the mouse is holding the sleigh.</summary>
        public bool Held { get { return held; } }

        /// <summary>Is (mx, my) on the sleigh or its reindeer team?</summary>
        public bool HitTest(float mx, float my)
        {
            if (!flying || k <= 0) return false;
            float dx = mx - x, dy = my - y;
            float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
            float lx = (dx * c + dy * s) / (dir * k), ly = (-dx * s + dy * c) / k; // inverse of ToWorld
            return lx > -48f && lx < 140f && ly > -56f && ly < 16f;
        }

        /// <summary>Caught by the mouse at (mx, my): it stops and struggles where it is held.</summary>
        public void Grab(float mx, float my)
        {
            if (!flying) return;
            held = true;
            holdDx = x - mx; holdDy = y - my;
        }

        /// <summary>Follows the mouse while held, kept on this monitor.</summary>
        public void Hold(float mx, float my, int h)
        {
            if (!held) return;
            x = M.Clamp(mx + holdDx, 0, w);
            y = M.Clamp(my + holdDy, 60f * k, h * 0.75f);
        }

        /// <summary>Let go: it flies on from where it was let go, the way it was heading.</summary>
        public void Release()
        {
            if (!held) return;
            held = false;
            baseY = y - (PathY(x) - baseY);
        }

        public bool Flying { get { return flying; } }
        public float X { get { return x; } }
        public float Vx { get { return dir * Speed * scale; } }
        /// <summary>Where a present falls from: the sack at the back of the sleigh.</summary>
        public PointF Sack { get { return ToWorld(-34f, -20f); } }

        float PathY(float px)
        {
            return baseY + amp * (float)Math.Sin(phase + px / Math.Max(1, w) * M.Tau * waves);
        }

        public void Update(float dt)
        {
            if (!Active) return;
            t += dt;

            if (flying && held)
            {
                // Struggling in the hand: shaking side to side, shedding sparkles.
                angle = 0.2f * (float)Math.Sin(t * 22f);
                glintAcc += 70f * dt;
            }
            else if (flying)
            {
                float vx = dir * Speed * scale;
                x += vx * dt;
                y = PathY(x);
                float slope = PathY(x + dir) - y; // dy per pixel travelled
                float want = (float)Math.Atan(slope) * dir; // mirrored drawing: tilt flips with direction
                want = M.Clamp(want, -0.35f, 0.35f);
                angle += (want - angle) * Math.Min(1f, dt * 4f);

                glintAcc += 45f * dt;
                if ((dir > 0 && x > w + 170f * k) || (dir < 0 && x < -170f * k)) flying = false;
            }

            if (flying)
            {
                // Sparkles shaken loose from the sleigh's runners.
                while (glintAcc >= 1f)
                {
                    glintAcc -= 1f;
                    PointF p = ToWorld(Rand.Range(-42f, -10f), Rand.Range(4f, 12f));
                    var gl = new Glint();
                    gl.X = p.X; gl.Y = p.Y;
                    gl.Vx = -dir * Rand.Range(10f, 40f) * scale;
                    gl.Vy = Rand.Range(10f, 45f) * scale;
                    gl.Max = gl.Life = Rand.Range(0.8f, 1.8f);
                    gl.R = Rand.Range(0.8f, 2.2f) * k;
                    glints.Add(gl);
                }
            }

            for (int i = glints.Count - 1; i >= 0; i--)
            {
                var gl = glints[i];
                gl.Life -= dt;
                if (gl.Life <= 0) { glints.RemoveAt(i); continue; }
                gl.X += gl.Vx * dt;
                gl.Y += gl.Vy * dt;
                gl.Vx *= 1f - Math.Min(1f, dt * 1.5f);
            }
        }

        /// <summary>Local (team-facing-right, unscaled) point to overlay coordinates.</summary>
        PointF ToWorld(float lx, float ly)
        {
            float sx = dir * k * lx, sy = k * ly;
            float c = (float)Math.Cos(angle), s = (float)Math.Sin(angle);
            return new PointF(x + sx * c - sy * s, y + sx * s + sy * c);
        }

        public void Draw(Canvas c)
        {
            if (!Active) return;
            var g = c.Gdi;

            using (var glow = new SolidBrush(Color.White))
                foreach (var gl in glints)
                {
                    float a = gl.Life / gl.Max;
                    float tw = 0.6f + 0.4f * (float)Math.Sin(t * 18f + gl.X * 0.13f);
                    int al = (int)(255 * a * tw);
                    glow.Color = Color.FromArgb(al, 255, 236, 170);
                    float r = gl.R * (0.6f + 0.4f * a);
                    g.FillEllipse(glow, gl.X - r, gl.Y - r, r * 2, r * 2);
                    if (gl.R > 1.6f * k)
                        using (var p = new Pen(Color.FromArgb(al / 2, 255, 250, 220), 0.8f * k))
                        {
                            g.DrawLine(p, gl.X - r * 2.5f, gl.Y, gl.X + r * 2.5f, gl.Y);
                            g.DrawLine(p, gl.X, gl.Y - r * 2.5f, gl.X, gl.Y + r * 2.5f);
                        }
                    int R = (int)(r * 2.5f) + 2;
                    c.MarkDirty(new Rectangle((int)gl.X - R, (int)gl.Y - R, R * 2, R * 2));
                }

            if (!flying) return;

            var saved = g.Transform;
            g.TranslateTransform(x, y);
            g.RotateTransform(angle * 180f / (float)Math.PI);
            g.ScaleTransform(dir * k, k);

            float gallop = t * (held ? 22f : 10f); // kicking hard while held
            var deer = new PointF[3];
            for (int i = 0; i < 3; i++)
                deer[i] = new PointF(32f + i * 36f, -6f + 2.5f * (float)Math.Sin(gallop - i * 0.8f));

            // Traces from the sleigh to each reindeer, and Santa's reins to the lead pair.
            using (var trace = new Pen(Color.FromArgb(255, 110, 70, 40), 1.3f))
            using (var rein = new Pen(Color.FromArgb(255, 150, 40, 40), 1f))
            {
                PointF prev = new PointF(6f, -8f);
                foreach (var d in deer)
                {
                    g.DrawLine(trace, prev.X, prev.Y, d.X - 11f, d.Y);
                    prev = new PointF(d.X + 9f, d.Y - 1f);
                }
                g.DrawLine(rein, -5f, -19f, deer[0].X + 10f, deer[0].Y - 6f);
            }

            DrawSleigh(g);
            for (int i = 0; i < 3; i++) DrawDeer(g, deer[i].X, deer[i].Y, gallop - i * 0.8f, i == 2);

            g.Transform = saved;
            saved.Dispose();

            // Dirty box: the corners of the team's local bounds, in overlay space.
            float l = float.MaxValue, tp = float.MaxValue, r2 = float.MinValue, b = float.MinValue;
            foreach (var p in new[] { ToWorld(-50, -56), ToWorld(140, -56), ToWorld(-50, 18), ToWorld(140, 18) })
            {
                l = Math.Min(l, p.X); r2 = Math.Max(r2, p.X);
                tp = Math.Min(tp, p.Y); b = Math.Max(b, p.Y);
            }
            c.MarkDirty(new Rectangle((int)l - 4, (int)tp - 4, (int)(r2 - l) + 8, (int)(b - tp) + 8));
        }

        static void DrawSleigh(Graphics g)
        {
            using (var sack = new SolidBrush(Color.FromArgb(255, 120, 80, 50)))
            using (var gift = new SolidBrush(Color.FromArgb(255, 40, 150, 80)))
            using (var ribbon = new SolidBrush(Color.FromArgb(255, 240, 200, 60)))
            using (var suit = new SolidBrush(Color.FromArgb(255, 205, 30, 40)))
            using (var fur = new SolidBrush(Color.White))
            using (var skin = new SolidBrush(Color.FromArgb(255, 255, 214, 182)))
            using (var dark = new SolidBrush(Color.FromArgb(255, 35, 30, 30)))
            using (var body = new SolidBrush(Color.FromArgb(255, 180, 20, 35)))
            using (var gold = new Pen(Color.FromArgb(255, 235, 185, 60), 1.6f))
            using (var runner = new Pen(Color.FromArgb(255, 220, 170, 50), 2f))
            {
                // Sack of presents at the back.
                g.FillEllipse(sack, -42, -30, 16, 18);
                g.FillRectangle(gift, -38, -36, 9, 8);
                g.FillRectangle(ribbon, -34.5f, -36, 2, 8);

                // Santa: coat, arm with the reins, face, beard, hat.
                g.FillEllipse(suit, -26, -32, 17, 22);
                g.FillEllipse(suit, -14, -24, 10, 6);
                g.FillEllipse(dark, -7, -22, 5, 5);
                g.FillEllipse(skin, -22, -41, 10, 10);
                g.FillEllipse(fur, -19, -36, 10, 9);
                g.FillEllipse(fur, -17, -38, 6, 3);
                g.FillEllipse(dark, -15.5f, -38.5f, 1.8f, 1.8f);
                g.FillPolygon(suit, new[] { new PointF(-23, -39), new PointF(-12, -40), new PointF(-18, -48), new PointF(-27, -49) });
                g.FillRectangle(fur, -24, -41, 13, 3);
                g.FillEllipse(fur, -30, -51, 5, 5);

                // The sleigh: a red tub with a curled front and gold trim.
                var tub = new[]
                {
                    new PointF(-40, -18), new PointF(-34, -15), new PointF(-4, -14), new PointF(4, -16),
                    new PointF(9, -12), new PointF(6, 2), new PointF(-32, 4), new PointF(-40, -4)
                };
                g.FillPolygon(body, tub);
                g.DrawLine(gold, -40, -18, -34, -15);
                g.DrawLine(gold, -34, -15, -4, -14);
                g.DrawLine(gold, -4, -14, 4, -16);
                g.DrawEllipse(gold, -26, -10, 10, 7);
                g.DrawEllipse(gold, -12, -10, 7, 7);

                // Runners.
                g.DrawLine(runner, -30, 3, -30, 10);
                g.DrawLine(runner, -6, 2, -6, 10);
                g.DrawLine(runner, -40, 10, 6, 10);
                g.DrawBezier(runner, 6, 10, 14, 10, 17, 4, 11, 1);
                g.DrawLine(runner, -40, 10, -43, 7);
            }
        }

        void DrawDeer(Graphics g, float ox, float oy, float ph, bool rudolph)
        {
            float sw = (float)Math.Sin(ph);
            using (var leg = new Pen(Color.FromArgb(255, 95, 58, 32), 2.2f))
            using (var coat = new SolidBrush(Color.FromArgb(255, 150, 95, 55)))
            using (var belly = new SolidBrush(Color.FromArgb(255, 200, 160, 115)))
            using (var dark = new SolidBrush(Color.FromArgb(255, 30, 22, 18)))
            using (var white = new SolidBrush(Color.White))
            using (var antler = new Pen(Color.FromArgb(255, 205, 170, 120), 1.5f))
            using (var collar = new Pen(Color.FromArgb(255, 190, 30, 40), 2f))
            using (var bell = new SolidBrush(Color.FromArgb(255, 240, 200, 60)))
            {
                leg.StartCap = leg.EndCap = LineCap.Round;
                antler.StartCap = antler.EndCap = LineCap.Round;

                // Legs: front pair reaches forward, back pair kicks back, in a flying gallop.
                Leg(g, leg, ox + 8, oy + 3, 0.9f + 0.5f * sw, -1.1f);
                Leg(g, leg, ox + 6, oy + 3, 0.6f + 0.5f * sw, -1.2f);
                Leg(g, leg, ox - 8, oy + 3, -0.9f - 0.5f * sw, 0.8f);
                Leg(g, leg, ox - 10, oy + 3, -1.2f - 0.5f * sw, 0.7f);

                g.FillEllipse(white, ox - 16, oy - 6, 5, 4); // tail
                g.FillEllipse(coat, ox - 13, oy - 6, 26, 12);
                g.FillEllipse(belly, ox - 8, oy, 16, 5);
                g.FillPolygon(coat, new[] { new PointF(ox + 6, oy - 4), new PointF(ox + 12, oy), new PointF(ox + 18, oy - 13), new PointF(ox + 12, oy - 16) });
                g.DrawLine(collar, ox + 8, oy - 3, ox + 14, oy - 8);
                g.FillEllipse(bell, ox + 10, oy - 5, 3, 3);

                // Antlers.
                g.DrawLine(antler, ox + 15, oy - 19, ox + 12, oy - 27);
                g.DrawLine(antler, ox + 13.5f, oy - 23, ox + 17, oy - 26);
                g.DrawLine(antler, ox + 12, oy - 27, ox + 9, oy - 30);
                g.DrawLine(antler, ox + 17, oy - 19, ox + 19, oy - 27);
                g.DrawLine(antler, ox + 18.5f, oy - 24, ox + 22, oy - 25);

                // Head, ear, eye, snout.
                g.FillEllipse(coat, ox + 11, oy - 20, 11, 8);
                g.FillEllipse(coat, ox + 18, oy - 18, 7, 5);
                g.FillPolygon(coat, new[] { new PointF(ox + 13, oy - 18), new PointF(ox + 8, oy - 22), new PointF(ox + 14, oy - 20) });
                g.FillEllipse(dark, ox + 16.5f, oy - 18, 1.8f, 1.8f);

                if (rudolph)
                {
                    float pulse = 0.65f + 0.35f * (float)Math.Sin(t * 5f);
                    using (var halo = new SolidBrush(Color.FromArgb((int)(90 * pulse), 255, 60, 50)))
                        g.FillEllipse(halo, ox + 18.5f, oy - 21, 12, 12);
                    using (var halo = new SolidBrush(Color.FromArgb((int)(150 * pulse), 255, 80, 60)))
                        g.FillEllipse(halo, ox + 21, oy - 18.5f, 7, 7);
                    using (var nose = new SolidBrush(Color.FromArgb(255, 255, 40, 40)))
                        g.FillEllipse(nose, ox + 22.5f, oy - 17, 4, 4);
                    g.FillEllipse(white, ox + 23.3f, oy - 16.5f, 1.3f, 1.3f);
                }
                else g.FillEllipse(dark, ox + 23, oy - 16.5f, 2.6f, 2.6f);
            }
        }

        /// <summary>A two-segment leg: thigh at angle a from straight down (+ is forward), shin bent by 'bend'.</summary>
        static void Leg(Graphics g, Pen p, float hx, float hy, float a, float bend)
        {
            float kx = hx + (float)Math.Sin(a) * 7f, ky = hy + (float)Math.Cos(a) * 7f;
            float b = a + bend;
            float fx = kx + (float)Math.Sin(b) * 6f, fy = ky + (float)Math.Cos(b) * 6f;
            g.DrawLines(p, new[] { new PointF(hx, hy), new PointF(kx, ky), new PointF(fx, fy) });
        }
    }
}
