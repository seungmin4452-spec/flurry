using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Flurry
{
    class Snowball
    {
        public float X, Y, Vx, Vy, R, Angle;
        public bool Air;      // flying (thrown, knocked off, or carried)
        public bool Carried;  // lifted and following the cursor
        public int Dir = 1;   // last rolling direction (the carrot points this way)
        public Snowball Below, Above; // stacked into a snowman
        public Ledge On;      // resting on the snow on top of a window (null: the taskbar drift)
    }

    /// <summary>
    /// Snowballs on the ground drift. The overlay is click-through, so the Ctrl key is the "hand":
    ///  - hold Ctrl with the cursor in the snow: a ball forms and rolls along with the cursor, growing;
    ///  - hold Ctrl on an existing ball to grab it; raise the cursor to lift it, lower it to set it down;
    ///  - let go of Ctrl while carrying to throw it with the cursor's speed: a fast ball bursts on impact;
    ///  - roll or drop a smaller ball onto a bigger one to stack them (two or three make a snowman);
    ///  - without Ctrl, a fast swipe kicks a ball or knocks the top off a stack.
    /// </summary>
    class Snowballs
    {
        public readonly List<Snowball> Balls = new List<Snowball>();
        /// <summary>A ball burst: (x, y, vx, vy, area).</summary>
        public Action<float, float, float, float, float> Splat;
        readonly int W;
        readonly float scale;
        Snowball held;
        bool wasButton;
        const int MaxBalls = 12;
        const int MaxStack = 3;

        readonly int Hh;

        public Snowballs(int w, int h, float scale) { W = w; Hh = h; this.scale = scale; }

        /// <summary>
        /// Asks the app to move a ball (with anything stacked on it) to the monitor that contains the
        /// local point (x, y). Returns true if another monitor took it.
        /// </summary>
        public Func<Snowball, float, float, bool, bool> HandOff;

        bool TryLeave(Snowball b, float x, float y, bool isHeld)
        {
            var h = HandOff;
            if (h == null) return false;
            Detach(b);
            if (!h(b, x, y, isHeld)) return false;
            for (var c = b; c != null; c = c.Above) Balls.Remove(c);
            if (held == b) held = null;
            return true;
        }

        /// <summary>A ball arriving from another monitor. k converts its size to this monitor's pixels.</summary>
        public void Adopt(Snowball b, float x, float y, float k, bool isHeld)
        {
            for (var c = b; c != null; c = c.Above) { c.R *= k; c.Vx *= k; c.Vy *= k; Balls.Add(c); }
            b.X = isHeld ? x : M.Clamp(x, b.R, W - b.R);
            b.Y = y;
            if (isHeld) { held = b; wasButton = true; }
            else if (!b.Air && b.On == null) { b.Air = true; b.Vy = 0; } // falls onto this monitor's ground
        }

        public void Clear() { Balls.Clear(); held = null; }

        static Snowball Base(Snowball b) { while (b.Below != null) b = b.Below; return b; }
        static Snowball Top(Snowball b) { while (b.Above != null) b = b.Above; return b; }
        static int Height(Snowball b) { int n = 1; b = Base(b); while (b.Above != null) { b = b.Above; n++; } return n; }
        static bool SameStack(Snowball a, Snowball b) { return Base(a) == Base(b); }

        static void Grow(Snowball b, float area, float maxR)
        {
            if (area <= 0 || b.R >= maxR) return;
            b.R = Math.Min(maxR, (float)Math.Sqrt(b.R * b.R + area / Math.PI));
        }

        // Window ledges for this frame (global coordinates) and this monitor's origin.
        List<Ledge> lg;
        float ox, oy;

        float RestY(Snowball b, Drift d, float ground)
        {
            if (b.Below != null) return b.Below.Y - b.Below.R * 0.8f - b.R * 0.9f;
            float h, top;
            if (b.On != null)
            {
                h = b.On.Drift.HeightAt(M.Clamp(b.X + ox - b.On.Left, 0, b.On.Width - 1));
                top = b.On.Top - oy;
            }
            else
            {
                h = d.HeightAt(M.Clamp(b.X, 0, W - 1));
                top = ground;
            }
            return top - h - b.R + Math.Min(h * 0.5f, b.R * 0.25f); // pressed a little into the snow
        }

        float SurfH(Snowball b, Drift d, float x)
        {
            return b.On == null ? d.HeightAt(x) : b.On.Drift.HeightAt(x + ox - b.On.Left);
        }

        float TakeAt(Snowball b, Drift d, float x, float halfW, float thickness)
        {
            return b.On == null ? d.Take(x, halfW, thickness) : b.On.Drift.Take(x + ox - b.On.Left, halfW, thickness);
        }

        /// <summary>Is the window under this ball still there, and the spot under it uncovered?</summary>
        bool LedgeHolds(Snowball b)
        {
            var l = b.On;
            if (l == null || lg == null || !lg.Contains(l)) return false;
            int i = l.CellAt(b.X + ox);
            return i >= 0 && l.Visible[i];
        }

        /// <summary>The window ledge whose snow surface is near (mx, my), if any.</summary>
        Ledge LedgeNear(float mx, float my, float above, float below)
        {
            if (lg == null) return null;
            foreach (var l in lg)
            {
                int i = l.CellAt(mx + ox);
                if (i < 0 || !l.Visible[i]) continue;
                float top = l.Top - oy, h = l.Drift.H[i];
                if (my >= top - h - above && my <= top + below) return l;
            }
            return null;
        }

        /// <summary>A ledge with enough snow to start a ball at the cursor.</summary>
        Ledge SnowyLedgeAt(float mx, float my)
        {
            var l = LedgeNear(mx, my, 20f * scale, 10f * scale);
            return l != null && l.Drift.HeightAt(mx + ox - l.Left) >= 2f * scale ? l : null;
        }

        /// <summary>The ledge a falling or lowered ball's bottom crosses between y0 and y1.</summary>
        Ledge LedgeCrossed(Snowball b, float y0, float y1)
        {
            if (lg == null) return null;
            foreach (var l in lg)
            {
                int i = l.CellAt(b.X + ox);
                if (i < 0 || !l.Visible[i]) continue;
                float surf = l.Top - oy - l.Drift.H[i];
                if (y0 + b.R * 0.75f <= surf && y1 + b.R * 0.75f >= surf) return l;
            }
            return null;
        }

        Snowball Touched(float mx, float my)
        {
            Snowball touched = null;
            float best = float.MaxValue;
            foreach (var b in Balls)
            {
                float dx = mx - b.X, dy = my - b.Y, rr = b.R + 10f * scale;
                float d2 = dx * dx + dy * dy;
                if (d2 < rr * rr && d2 < best) { best = d2; touched = b; }
            }
            return touched;
        }

        static void Detach(Snowball b)
        {
            if (b.Below != null) { b.Below.Above = null; b.Below = null; }
        }

        void Burst(Snowball b)
        {
            if (b.Above != null) { b.Above.Below = null; b.Above.Air = true; b.Above.Vy = -60f * scale; }
            Detach(b);
            if (held == b) held = null;
            var sp = Splat;
            if (sp != null) sp(b.X, b.Y, b.Vx, b.Vy, (float)Math.PI * b.R * b.R);
            Balls.Remove(b);
        }

        public bool Holding { get { return held != null; } }

        /// <summary>Crushes every ball on the ground touching [x0, x1] (with anything stacked on it). Returns the snow area.</summary>
        public float Smash(float x0, float x1)
        {
            float area = 0;
            for (int i = Balls.Count - 1; i >= 0; i--)
            {
                if (i >= Balls.Count) continue;
                var b = Balls[i];
                if (b.Below != null || b.Air || b.On != null || b.X + b.R < x0 || b.X - b.R > x1) continue;
                for (var c = b; c != null; c = c.Above)
                {
                    area += (float)Math.PI * c.R * c.R;
                    if (held == c) held = null;
                    Balls.Remove(c);
                }
            }
            return area;
        }

        /// <summary>Is the cursor where Ctrl+click would grab something (so the overlay should take the click)?</summary>
        public bool CanGrabAt(Drift d, float ground, float mx, float my)
        {
            if (Touched(mx, my) != null || SnowyLedgeAt(mx, my) != null) return true;
            float h = (mx >= 0 && mx < W) ? d.HeightAt(mx) : 0;
            return h >= 2f * scale && my >= ground - h - 20f * scale && my <= ground + 10f * scale;
        }

        public void Update(float dt, Drift d, float ground, bool mouseIn, float mx, float my,
            float mvx, float mvy, bool ctrl, bool button, float sweepSpeed, float maxR,
            List<Ledge> ledges, float originX, float originY)
        {
            float s = scale;
            lg = ledges; ox = originX; oy = originY;
            if (held != null && !Balls.Contains(held)) held = null; // melted away
            bool press = button && !wasButton;
            wasButton = button;

            // --- The hand: Ctrl+click grabs, keep the button down to hold, let go to throw ---
            bool onThis = mx >= 0 && mx < W && my >= 0 && my < Hh;
            if (held != null)
            {
                if (button && !onThis && TryLeave(held, mx, my, true)) { } // dragged onto another monitor
                else if (!button || !mouseIn)
                {
                    float cap = 3500f * s;
                    held.Vx = M.Clamp(mvx, -cap, cap);
                    // Lifted, or flung upward off the ground: it flies. Otherwise it keeps rolling.
                    if (held.Carried || mvy < -200f * s) { held.Vy = M.Clamp(mvy, -cap, cap); held.Air = true; }
                    else held.Vy = 0;
                    held.Carried = false;
                    held = null;
                }
            }
            else if (press && ctrl && mouseIn)
            {
                var t = Touched(mx, my);
                if (t != null)
                {
                    held = t;
                    if (t.Below != null || t.Air) { Detach(t); t.Air = true; t.Carried = true; }
                }
                else if (CanGrabAt(d, ground, mx, my) && Balls.Count < MaxBalls)
                {
                    var b = new Snowball();
                    b.X = mx; b.R = 5f * s;
                    b.On = SnowyLedgeAt(mx, my); // a window's snow, or the taskbar's
                    TakeAt(b, d, mx, 9f * s, 3f * s);
                    b.Y = RestY(b, d, ground);
                    Balls.Add(b);
                    held = b;
                }
            }
            else if (held == null && mouseIn && !button)
            {
                float hitSpeed = sweepSpeed * 1.8f;
                var t = Touched(mx, my);
                if (t != null && mvx * mvx + mvy * mvy > hitSpeed * hitSpeed)
                {
                    if (t.Below != null) { Detach(t); t.Air = true; t.Vx = mvx * 0.5f; t.Vy = Math.Min(mvy * 0.3f, -120f * s); }
                    else if (!t.Air) t.Vx = mvx * 0.7f;
                }
            }

            if (held != null)
            {
                var b = held;
                if (!b.Carried)
                {
                    // Keep up with the cursor: close most of the gap every frame.
                    b.Vx = dt > 0 ? (mx - b.X) * Math.Min(1f, dt * 35f) / dt : 0;
                    if (my < b.Y - b.R - 12f * s) { Detach(b); b.Carried = true; b.Air = true; b.On = null; } // lifted
                }
                else
                {
                    float k = Math.Min(1f, dt * 40f);
                    float y0 = b.Y;
                    b.X += (mx - b.X) * k;
                    b.Y += (my - b.Y) * k;
                    b.Vx = 0; b.Vy = 0;
                    var onto = b.Y > y0 ? LedgeCrossed(b, y0, b.Y) : null;
                    b.On = onto;
                    if (onto != null || b.Y >= RestY(b, d, ground)) { b.Carried = false; b.Air = false; } // set down
                    else if (TryStackFromAbove(b)) held = null;
                }
            }

            // --- Physics for every ball not stacked on another ---
            float gravity = 900f * s;
            for (int i = Balls.Count - 1; i >= 0; i--)
            {
                if (i >= Balls.Count) continue;
                var b = Balls[i];
                if (b.Below != null || b.Carried) continue;
                if (b.Air) { FlyStep(b, dt, gravity, d, ground); continue; }

                if (b != held)
                {
                    float hl = SurfH(b, d, b.X - b.R * 0.5f), hr = SurfH(b, d, b.X + b.R * 0.5f);
                    b.Vx += (hl - hr) / b.R * 220f * s * dt; // downhill on the drift
                    b.Vx *= (float)Math.Exp(-1.8 * dt);
                    if (Math.Abs(b.Vx) < 2f * s) b.Vx = 0;
                }
                float dx = b.Vx * dt;
                b.X += dx;
                if (dx != 0)
                {
                    b.Dir = dx > 0 ? 1 : -1;
                    float picked = TakeAt(b, d, b.X, b.R * 0.45f, Math.Abs(dx) * 0.3f);
                    if (b.Above == null) Grow(b, picked * 0.9f, maxR);
                    b.Angle += dx / b.R;
                }
                if (b.On != null && !LedgeHolds(b))
                {
                    // Rolled off the end of the window, or the window moved or closed: it falls.
                    b.On = null; b.Air = true; b.Vy = 0;
                    if (b == held) b.Carried = true;
                    continue;
                }
                if (b != held && ((b.X < b.R && b.Vx < 0) || (b.X > W - b.R && b.Vx > 0))
                    && TryLeave(b, b.X < b.R ? b.X - b.R : b.X + b.R, b.Y, false))
                    continue; // rolled onto the next monitor
                if (b.X < b.R) { b.X = b.R; b.Vx = Math.Abs(b.Vx) * 0.3f; }
                if (b.X > W - b.R) { b.X = W - b.R; b.Vx = -Math.Abs(b.Vx) * 0.3f; }
                b.Y = RestY(b, d, ground);
            }

            // --- Ground balls meeting: stack the smaller onto the bigger, or bump ---
            for (int i = 0; i < Balls.Count; i++)
                for (int j = i + 1; j < Balls.Count; j++)
                {
                    var a = Balls[i]; var b = Balls[j];
                    if (a.Below != null || b.Below != null || a.Air || b.Air || a.On != b.On) continue;
                    float dx = b.X - a.X, minD = (a.R + b.R) * 0.9f;
                    if (Math.Abs(dx) >= minD) continue;

                    var big = a.R >= b.R ? a : b;
                    var small = big == a ? b : a;
                    var top = Top(big);
                    if (small.Above == null && small.R <= top.R * 0.9f && Height(big) < MaxStack)
                    {
                        small.Below = top; top.Above = small;
                        small.Vx = 0;
                        if (held == small) held = null;
                        continue;
                    }
                    float ma = a.R * a.R, mb = b.R * b.R;
                    float push = (minD - Math.Abs(dx)) * (dx >= 0 ? 1 : -1);
                    a.X -= push * mb / (ma + mb);
                    b.X += push * ma / (ma + mb);
                    float v = (a.Vx * ma + b.Vx * mb) / (ma + mb);
                    a.Vx = v + (v - a.Vx) * 0.3f;
                    b.Vx = v + (v - b.Vx) * 0.3f;
                }

            // --- Stacked balls ride on the one below ---
            foreach (var b in Balls)
            {
                if (b.Below != null) continue;
                for (var c = b.Above; c != null; c = c.Above)
                {
                    c.X = c.Below.X;
                    c.Y = RestY(c, d, ground);
                    c.Dir = Top(b).Dir;
                }
            }

            // --- Slow melt ---
            for (int i = Balls.Count - 1; i >= 0; i--)
            {
                var b = Balls[i];
                b.R -= 0.015f * s * dt;
                if (b.R > 2.5f * s) continue;
                if (b.Above != null) { b.Above.Below = b.Below; if (b.Below == null) b.Above.Air = true; }
                if (b.Below != null) b.Below.Above = b.Above;
                if (held == b) held = null;
                Balls.RemoveAt(i);
            }
        }

        /// <summary>A carried or falling ball coming down onto the top of a stack settles on it.</summary>
        bool TryStackFromAbove(Snowball b)
        {
            if (b.Above != null) return false;
            foreach (var o in Balls)
            {
                if (o == b || o.Above != null || SameStack(o, b) || Base(o).Air) continue;
                if (b.R > o.R * 0.9f || Height(o) >= MaxStack) continue;
                float dx = b.X - o.X, dy = o.Y - b.Y;
                if (Math.Abs(dx) < o.R * 0.6f && dy > 0 && dy < (o.R + b.R) * 0.95f)
                {
                    b.Below = o; o.Above = b;
                    b.Air = false; b.Carried = false; b.Vx = 0; b.Vy = 0;
                    return true;
                }
            }
            return false;
        }

        void FlyStep(Snowball b, float dt, float gravity, Drift d, float ground)
        {
            float s = scale;
            float burst = 520f * s;
            float y0 = b.Y;
            b.On = null;
            b.Vy += gravity * dt;
            b.Vx *= (float)Math.Exp(-0.3 * dt);
            b.X += b.Vx * dt;
            b.Y += b.Vy * dt;
            b.Angle += b.Vx * dt / b.R;

            // Hitting another ball.
            foreach (var o in Balls)
            {
                if (o == b || o.Carried || SameStack(o, b)) continue;
                float dx = o.X - b.X, dy = o.Y - b.Y, rr = (o.R + b.R) * 0.85f;
                if (dx * dx + dy * dy >= rr * rr) continue;
                float speed = (float)Math.Sqrt(b.Vx * b.Vx + b.Vy * b.Vy);
                if (speed > burst)
                {
                    float m = b.R * b.R / (o.R * o.R);
                    if (o.Below != null)
                    {
                        Detach(o); o.Air = true;
                        o.Vx = b.Vx * Math.Min(1f, 0.6f * m + 0.2f); o.Vy = -150f * s;
                    }
                    else if (!o.Air) o.Vx += b.Vx * Math.Min(1f, 0.5f * m);
                    Burst(b);
                    return;
                }
                if (b.Vy > 0 && TryStackFromAbove(b)) return;
                b.Vx = -b.Vx * 0.3f;
                break;
            }

            if (b.Vy > 0 && TryStackFromAbove(b)) return;

            if (b.X < b.R || b.X > W - b.R)
            {
                if (TryLeave(b, b.X < b.R ? b.X - b.R : b.X + b.R, b.Y, false)) return; // flew onto the next monitor
                if (Math.Abs(b.Vx) > burst) { Burst(b); return; }
                b.X = M.Clamp(b.X, b.R, W - b.R);
                b.Vx = -b.Vx * 0.3f;
            }

            // Coming down onto the snow on top of a window.
            var onto = b.Vy > 0 ? LedgeCrossed(b, y0, b.Y) : null;
            if (onto != null)
            {
                if (b.Vy > burst || Math.Abs(b.Vx) > burst * 1.3f) { Burst(b); return; }
                b.On = onto;
                b.Y = RestY(b, d, ground); b.Vy = 0; b.Air = false; b.Vx *= 0.5f;
                return;
            }

            float rest = RestY(b, d, ground);
            if (b.Vy > 0 && b.Y >= rest)
            {
                if (b.Vy > burst || Math.Abs(b.Vx) > burst * 1.3f) { Burst(b); return; }
                b.Y = rest; b.Vy = 0; b.Air = false; b.Vx *= 0.5f;
            }
        }

        static readonly Color Lit = Color.FromArgb(255, 255, 255, 255);
        static readonly Color Shade = Color.FromArgb(255, 200, 216, 238);

        public void Draw(Canvas c)
        {
            if (Balls.Count == 0) return;
            var g = c.Gdi;
            // Bottom of each stack first, so the balls above overlap it.
            foreach (var root in Balls)
            {
                if (root.Below != null) continue;
                int h = Height(root);
                int level = 0;
                for (var b = root; b != null; b = b.Above, level++)
                {
                    DrawBall(g, b);
                    if (h >= 2 && b.Above == null) DrawFace(g, b);
                    else if (h == 3 && level == 1) DrawBody(g, b);
                    int pad = (int)(b.R * 0.9f) + 4;
                    c.MarkDirty(new Rectangle((int)(b.X - b.R) - pad, (int)(b.Y - b.R) - 4,
                        (int)(b.R * 2) + pad * 2, (int)(b.R * 2) + 8));
                }
            }
        }

        void DrawBall(Graphics g, Snowball b)
        {
            var rect = new RectangleF(b.X - b.R, b.Y - b.R, b.R * 2, b.R * 2);
            using (var br = new LinearGradientBrush(rect, Lit, Shade, 60f))
                g.FillEllipse(br, rect);
            using (var pen = new Pen(Color.FromArgb(90, 110, 135, 170), Math.Max(1f, scale)))
                g.DrawEllipse(pen, rect);

            // A few specks that turn with the ball, so rolling is visible.
            using (var sp = new SolidBrush(Color.FromArgb(150, 175, 195, 222)))
                for (int k = 0; k < 4; k++)
                {
                    float a = b.Angle + k * 1.57f + (k & 1) * 0.6f;
                    float rr = b.R * (k % 2 == 0 ? 0.55f : 0.3f);
                    float px = b.X + (float)Math.Cos(a) * rr, py = b.Y + (float)Math.Sin(a) * rr;
                    float d = Math.Max(1.5f * scale, b.R * 0.12f);
                    g.FillEllipse(sp, px - d / 2, py - d / 2, d, d);
                }
        }

        void DrawFace(Graphics g, Snowball b)
        {
            float r = b.R, e = Math.Max(1.5f * scale, r * 0.11f);
            float fx = b.X + b.Dir * r * 0.12f;
            using (var coal = new SolidBrush(Color.FromArgb(255, 35, 35, 40)))
            {
                g.FillEllipse(coal, fx - r * 0.3f - e / 2, b.Y - r * 0.2f - e / 2, e, e);
                g.FillEllipse(coal, fx + r * 0.3f - e / 2, b.Y - r * 0.2f - e / 2, e, e);
                for (int k = -2; k <= 2; k++) // a coal smile
                {
                    float m = e * 0.7f;
                    g.FillEllipse(coal, fx + k * r * 0.13f - m / 2, b.Y + r * 0.38f - Math.Abs(k) * r * 0.06f - m / 2, m, m);
                }
            }
            var nose = new[]
            {
                new PointF(fx, b.Y - r * 0.02f - r * 0.09f),
                new PointF(fx, b.Y - r * 0.02f + r * 0.09f),
                new PointF(fx + b.Dir * r * 0.6f, b.Y + r * 0.04f)
            };
            using (var carrot = new SolidBrush(Color.FromArgb(255, 240, 125, 30)))
                g.FillPolygon(carrot, nose);
        }

        void DrawBody(Graphics g, Snowball b)
        {
            float r = b.R, e = Math.Max(1.5f * scale, r * 0.12f);
            using (var coal = new SolidBrush(Color.FromArgb(255, 35, 35, 40)))
                for (int k = -1; k <= 1; k++)
                    g.FillEllipse(coal, b.X - e / 2, b.Y + k * r * 0.35f - e / 2, e, e);
            using (var stick = new Pen(Color.FromArgb(255, 110, 72, 40), Math.Max(1.5f * scale, r * 0.07f)))
            {
                stick.StartCap = stick.EndCap = LineCap.Round;
                g.DrawLine(stick, b.X - r * 0.85f, b.Y - r * 0.1f, b.X - r * 1.75f, b.Y - r * 0.75f);
                g.DrawLine(stick, b.X - r * 1.45f, b.Y - r * 0.5f, b.X - r * 1.7f, b.Y - r * 0.3f);
                g.DrawLine(stick, b.X + r * 0.85f, b.Y - r * 0.1f, b.X + r * 1.75f, b.Y - r * 0.75f);
                g.DrawLine(stick, b.X + r * 1.45f, b.Y - r * 0.5f, b.X + r * 1.7f, b.Y - r * 0.3f);
            }
        }
    }
}
