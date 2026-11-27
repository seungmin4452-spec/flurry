using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Flurry
{
    /// <summary>
    /// A snowplow that drives along the taskbar from one edge to the other. Its blade scrapes the
    /// drift clean, the scraped snow piles up in front of the blade and spills over in sprays,
    /// and snowballs in its way are crushed into the pile. Coordinates are overlay-local.
    /// </summary>
    class Plow
    {
        public bool Active;
        float x, pile, t;
        int dir = 1;
        readonly float scale;
        const float Speed = 150f; // DIP/s

        public Plow(float scale) { this.scale = scale; }

        public void Start(int w, int direction, float k)
        {
            dir = direction >= 0 ? 1 : -1;
            x = dir > 0 ? -60f * k : w + 60f * k;
            pile = 0;
            Active = true;
        }

        public void Update(float dt, SnowSim sim, int w, float k)
        {
            if (!Active) return;
            t += dt;
            float step = Speed * scale * dt;
            x += dir * step;
            float blade = x + dir * 60f * k; // front edge of the blade

            // Scrape: everything just behind the blade's front edge, down to the ground.
            float bw = 14f * k + step;
            pile += sim.Drift.Take(blade - dir * bw * 0.5f, bw * 0.5f, 1e6f);
            pile += sim.Balls.Smash(Math.Min(blade, blade - dir * bw), Math.Max(blade, blade - dir * bw));

            // The pile in front of the blade can only get so big: the rest sprays up and ahead.
            float cap = (30f * k) * (30f * k);
            if (pile > cap)
            {
                float over = (pile - cap) * Math.Min(1f, dt * 4f);
                pile -= over;
                int n = Math.Max(1, Math.Min(25, (int)(over / (6f * scale * scale))));
                float top = sim.Ground - (float)Math.Sqrt(pile) * 0.6f;
                for (int i = 0; i < n; i++)
                    sim.AddPuff(blade + dir * Rand.Range(0, 10f * k), top,
                        dir * Rand.Range(60f, 320f) * scale, -Rand.Range(150f, 420f) * scale,
                        Rand.Range(1.2f, 2.6f) * scale, over / n, 5f);
            }

            if ((dir > 0 && x > w + 80f * k) || (dir < 0 && x < -80f * k)) Active = false; // drove off with its pile
        }

        public void Draw(Canvas c, float ground, float k)
        {
            if (!Active) return;
            var g = c.Gdi;
            float blade = x + dir * 60f * k;

            // The pile being pushed: a white mound ahead of the blade.
            if (pile > 1f)
            {
                float pw = (float)Math.Sqrt(pile) * 1.3f, ph = (float)Math.Sqrt(pile) * 0.6f;
                float px = dir > 0 ? blade - pw * 0.25f : blade - pw * 0.75f;
                using (var br = new LinearGradientBrush(new RectangleF(px, ground - ph, pw, ph * 2 + 1),
                    Color.White, Color.FromArgb(255, 205, 220, 240), 90f))
                    g.FillPie(br, px, ground - ph, pw, ph * 2, 180, 180);
                c.MarkDirty(new Rectangle((int)px - 2, (int)(ground - ph) - 2, (int)pw + 4, (int)ph + 4));
            }

            var saved = g.Transform;
            g.TranslateTransform(x, ground);
            g.ScaleTransform(dir * k, k);

            using (var tire = new SolidBrush(Color.FromArgb(255, 30, 30, 34)))
            using (var hub = new SolidBrush(Color.FromArgb(255, 150, 155, 160)))
            using (var bodyBr = new SolidBrush(Color.FromArgb(255, 245, 140, 20)))
            using (var cabBr = new SolidBrush(Color.FromArgb(255, 255, 175, 40)))
            using (var glass = new SolidBrush(Color.FromArgb(255, 170, 215, 245)))
            using (var dark = new SolidBrush(Color.FromArgb(255, 60, 60, 66)))
            using (var steel = new SolidBrush(Color.FromArgb(255, 160, 170, 182)))
            using (var edge = new Pen(Color.FromArgb(255, 90, 95, 105), 1.5f))
            using (var stripe = new SolidBrush(Color.FromArgb(255, 40, 40, 44)))
            {
                // Chassis, dump bed, cab, hood.
                g.FillRectangle(dark, -50, -16, 96, 6);
                g.FillRectangle(bodyBr, -50, -36, 56, 21);
                for (int i = 0; i < 4; i++) g.FillRectangle(stripe, -46 + i * 14, -33, 6, 15);
                g.FillRectangle(cabBr, 8, -46, 26, 32);
                g.FillRectangle(glass, 17, -42, 14, 12);
                g.FillRectangle(cabBr, 34, -29, 11, 15);
                using (var lamp = new SolidBrush(Color.FromArgb(255, 255, 245, 190)))
                    g.FillRectangle(lamp, 42, -27, 3, 4);

                // Beacon on the roof, flashing.
                float flash = 0.5f + 0.5f * (float)Math.Sin(t * 9f);
                using (var beacon = new SolidBrush(Color.FromArgb(255, 255, (int)(120 + 100 * flash), 0)))
                    g.FillRectangle(beacon, 17, -51, 8, 5);
                using (var glow = new SolidBrush(Color.FromArgb((int)(110 * flash), 255, 190, 40)))
                    g.FillEllipse(glow, 13, -56, 16, 14);

                // Blade on its arm.
                g.FillRectangle(dark, 44, -14, 8, 4);
                var bladePts = new[] { new PointF(50, -2), new PointF(60, 0), new PointF(58, -28), new PointF(52, -24) };
                g.FillPolygon(steel, bladePts);
                g.DrawPolygon(edge, bladePts);

                // Wheels.
                foreach (var wx in new[] { -32f, 24f })
                {
                    g.FillEllipse(tire, wx - 9, -18, 18, 18);
                    g.FillEllipse(hub, wx - 4, -13, 8, 8);
                }
            }
            g.Transform = saved;
            saved.Dispose();

            float left = Math.Min(x - 56f * k, x + 64f * k * dir), right = Math.Max(x - 56f * k * dir, x + 64f * k * dir);
            left = Math.Min(left, x - 64f * k); right = Math.Max(right, x + 64f * k);
            c.MarkDirty(new Rectangle((int)left - 4, (int)(ground - 60f * k) - 4, (int)(right - left) + 8, (int)(62f * k) + 8));
        }
    }

    /// <summary>
    /// A ski-resort fan snow gun standing on the taskbar. It turns toward the cursor and blows
    /// a plume of snow that arcs through the air and settles on the ground and on windows.
    /// </summary>
    class SnowGun
    {
        public bool On;
        public bool Dragging;
        float x, aim = -0.8f, acc, t;
        int w;
        bool wasButton;
        readonly float scale;

        public SnowGun(float scale) { this.scale = scale; }

        /// <summary>Stands at the edge away from the cursor, so there's room to shoot.</summary>
        public void Start(int w, float cursorX, float k)
        {
            this.w = w;
            x = cursorX < w / 2f ? w - 60f * k : 60f * k;
            aim = cursorX < w / 2f ? -2.4f : -0.75f;
            On = true;
        }

        float PivotY(float ground, float k) { return ground - 40f * k; }

        /// <summary>Is the point on the gun (its drum or stand)?</summary>
        public bool HitTest(float mx, float my, float ground, float k)
        {
            if (!On) return false;
            float py = PivotY(ground, k);
            return Math.Abs(mx - x) < 40f * k && my > py - 40f * k && my < ground + 4f * k;
        }

        public void Update(float dt, SnowSim sim, bool mouseIn, float mx, float my, float k,
            int power, bool ctrl, bool button)
        {
            if (!On) { Dragging = false; return; }
            t += dt;
            float py = PivotY(sim.Ground, k);

            // Ctrl+drag moves it along the taskbar.
            bool press = button && !wasButton;
            wasButton = button;
            if (press && ctrl && mouseIn && HitTest(mx, my, sim.Ground, k)) Dragging = true;
            if (Dragging)
            {
                if (!button) Dragging = false;
                else x = M.Clamp(mx, 30f * k, w - 30f * k);
            }

            // Turn toward the cursor (upper half only: it shoots up and over).
            if (mouseIn && !Dragging)
            {
                float want = (float)Math.Atan2(my - py, mx - x);
                if (want > -0.15f && want < M.Tau / 4) want = -0.15f;
                else if (want >= M.Tau / 4 || want < -(float)Math.PI + 0.15f) want = -(float)Math.PI + 0.15f;
                float diff = want - aim;
                float maxTurn = 3f * dt;
                aim += M.Clamp(diff, -maxTurn, maxTurn);
            }

            // Blow snow.
            float ca = (float)Math.Cos(aim), sa = (float)Math.Sin(aim);
            float nx = x + ca * 36f * k, ny = py + sa * 36f * k;
            // Power 0..100: how much snow and how far it carries.
            float p = M.Clamp(power, 0, 100) / 100f;
            acc += (40f + 460f * p) * dt;
            float reach = 0.45f + 1.1f * p;
            while (acc >= 1f)
            {
                acc -= 1f;
                float a = aim + Rand.Range(-0.08f, 0.08f);
                float v = Rand.Range(650f, 1000f) * reach * scale;
                float r = Rand.Range(1.0f, 2.2f) * scale;
                sim.AddPuff(nx + Rand.Range(-4f, 4f) * k, ny + Rand.Range(-4f, 4f) * k,
                    (float)Math.Cos(a) * v, (float)Math.Sin(a) * v, r, 0, 6f);
            }
        }

        public void Draw(Canvas c, float ground, float k)
        {
            if (!On) return;
            var g = c.Gdi;
            float py = PivotY(ground, k);

            using (var leg = new Pen(Color.FromArgb(255, 70, 76, 86), 3f * k))
            {
                leg.StartCap = leg.EndCap = LineCap.Round;
                g.DrawLine(leg, x, py, x - 18f * k, ground);
                g.DrawLine(leg, x, py, x + 18f * k, ground);
                g.DrawLine(leg, x, py, x, ground);
            }

            var saved = g.Transform;
            g.TranslateTransform(x, py);
            g.RotateTransform(aim * 180f / (float)Math.PI);
            g.ScaleTransform(k, k);
            using (var drum = new SolidBrush(Color.FromArgb(255, 55, 95, 160)))
            using (var ring = new SolidBrush(Color.FromArgb(255, 200, 210, 222)))
            using (var grill = new Pen(Color.FromArgb(255, 30, 40, 55), 1.2f))
            using (var nozzle = new SolidBrush(Color.FromArgb(255, 120, 130, 140)))
            {
                g.FillRectangle(drum, -16, -13, 46, 26);
                g.FillRectangle(ring, 28, -15, 6, 30);
                g.FillRectangle(ring, -18, -14, 4, 28);
                for (int i = -10; i <= 10; i += 5) g.DrawLine(grill, -18, i, -14, i);
                g.FillRectangle(nozzle, 34, -10, 3, 20);
            }
            // Mist right at the mouth.
            using (var mist = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                for (int i = 0; i < 3; i++)
                {
                    float r = 6f + 4f * (float)Math.Sin(t * 13f + i * 2f);
                    g.FillEllipse(mist, 38 + i * 7 - r, -r, r * 2, r * 2);
                }
            g.Transform = saved;
            saved.Dispose();

            int R = (int)(70f * k);
            c.MarkDirty(new Rectangle((int)x - R, (int)py - R, R * 2, (int)(ground - py) + R + 4));
        }
    }
}
