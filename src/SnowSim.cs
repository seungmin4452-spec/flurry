using System;
using System.Collections.Generic;
using System.Drawing;

namespace Flurry
{
    class Flake
    {
        public float Vol; // snow this clump adds to the drift when it lands (0: from its size)
        public float X, Y, R, Fall, Phase, SwayAmp, SwayFreq, Depth, Rot, RotSpeed, Px, Py, Life;
        public int Design, AlphaIdx;
        public bool Puff; // thrown-up snow from sweeping; falls ballistically
    }

    /// <summary>Falling snow and the drift for one monitor.</summary>
    class SnowSim
    {
        public readonly List<Flake> Flakes = new List<Flake>();
        public readonly Drift Drift;
        public readonly Snowballs Balls;
        public readonly Plow Plow;
        public readonly SnowGun Gun;
        public float Ground;
        readonly int W, H;
        readonly float scale;
        float spawnAcc;
        bool first = true;
        const float FarDepth = 0.35f; // flakes shallower than this pass behind the drift

        public SnowSim(int w, int h, float scale, float ground)
        {
            W = w; H = h; this.scale = scale; Ground = ground;
            Drift = new Drift(w, scale);
            Balls = new Snowballs(w, h, scale);
            Balls.Splat = OnSplat;
            Plow = new Plow(scale);
            Gun = new SnowGun(scale);
        }

        float SpeedFactor(Settings s) { return 0.35f + 1.3f * s.Speed / 100f; }

        void Spawn(Settings s, float wind, bool anywhere)
        {
            var f = new Flake();
            float sizeK = s.Size / 100f;
            f.Depth = Rand.F();
            float d = (float)Math.Pow(f.Depth, 1.6);
            f.R = (1.1f + (2.0f + 6.0f * sizeK) * d) * scale * Rand.Range(0.8f, 1.2f);
            f.Fall = (22f + 70f * f.Depth) * Rand.Range(0.85f, 1.15f);
            f.Phase = Rand.Range(0, M.Tau);
            f.SwayFreq = Rand.Range(0.6f, 1.6f);
            f.SwayAmp = Rand.Range(6f, 22f) * (0.4f + 0.6f * f.Depth);
            f.Design = (f.R < 2.6f * scale || Rand.F() < 0.3f) ? 0 : 1 + Rand.Int(FlakeArt.Designs - 1);
            f.Rot = Rand.Range(0, 60);
            f.RotSpeed = Rand.Range(-40, 40);
            f.AlphaIdx = f.Depth < FarDepth ? 0 : 1;

            // Start upwind so a strong wind doesn't leave the windward side bare.
            float fallTime = H / (f.Fall * SpeedFactor(s) * scale);
            float upwind = M.Clamp(-wind * scale * fallTime * 0.5f, -W, W);
            f.X = Rand.Range(-0.05f * W, 1.05f * W) + upwind;
            f.Y = anywhere ? Rand.Range(-20, Ground) : -f.R * 3 - Rand.Range(0, 30 * scale);
            if (anywhere) f.X = Rand.Range(0, W);
            Flakes.Add(f);
        }

        void SpawnPuff(float x, float y, float mvx, float mvy)
        {
            var f = new Flake();
            f.Puff = true;
            f.X = x; f.Y = y;
            f.R = Rand.Range(1.0f, 2.4f) * scale;
            f.Px = mvx * Rand.Range(0.25f, 0.7f) + Rand.Range(-60, 60) * scale;
            f.Py = Math.Min(mvy * 0.3f, 0) - Rand.Range(80, 240) * scale;
            f.Life = 3f;
            f.Design = 0; f.AlphaIdx = 1; f.Depth = 1;
            Flakes.Add(f);
        }

        float plowWait = 20f;

        /// <summary>When the snow along the taskbar gets deep, a plow comes by and clears it.</summary>
        void AutoPlow(float dt, Settings s, float k)
        {
            if (!s.Drifts || !s.AutoPlow || Plow.Active) return;
            plowWait -= dt;
            if (plowWait > 0) return;
            plowWait = 2f; // look again in a couple of seconds
            float sum = 0;
            for (int i = 0; i < Drift.H.Length; i++) sum += Drift.H[i];
            float fill = sum / Drift.H.Length / Math.Max(1f, MaxH(s));
            if (fill < 0.6f) return;
            Plow.Start(W, Rand.F() < 0.5f ? 1 : -1, k);
            plowWait = 90f; // and not again right away
        }

        /// <summary>Loose snow thrown through the air (vol 0: worth its size when it lands).</summary>
        public void AddPuff(float x, float y, float vx, float vy, float r, float vol, float life)
        {
            var f = new Flake();
            f.Puff = true;
            f.X = x; f.Y = y; f.R = r; f.Vol = vol;
            f.Px = vx; f.Py = vy; f.Life = life;
            f.Design = 0; f.AlphaIdx = 1; f.Depth = 1;
            Flakes.Add(f);
        }

        /// <summary>A thrown snowball bursts into loose snow that falls and settles.</summary>
        void OnSplat(float x, float y, float vx, float vy, float area)
        {
            // All the snow the ball gathered goes back out: split it over the clumps.
            int n = Math.Min(260, Math.Max(10, (int)(area / (6f * scale * scale))));
            float vol = area / n;
            float speed = (float)Math.Sqrt(vx * vx + vy * vy);
            float spread = 120f * scale + speed * 0.25f;
            for (int i = 0; i < n; i++)
            {
                var f = new Flake();
                f.Puff = true;
                float a = Rand.Range(0, M.Tau), r = (float)Math.Sqrt(area / Math.PI) * Rand.F();
                f.X = x + (float)Math.Cos(a) * r; f.Y = y + (float)Math.Sin(a) * r;
                f.R = Math.Max(1.2f * scale, (float)Math.Sqrt(vol / Math.PI * 2f) * Rand.Range(0.6f, 1.1f));
                f.R = Math.Min(f.R, 4.5f * scale);
                f.Vol = vol;
                f.Px = vx * Rand.Range(0.05f, 0.35f) + Rand.Range(-spread, spread);
                f.Py = Math.Min(vy * 0.1f, 0) - Rand.Range(40f * scale, spread * 1.6f);
                f.Life = 7f;
                f.Design = 0; f.AlphaIdx = 1; f.Depth = 1;
                Flakes.Add(f);
            }
        }

        /// <summary>A clump of snow sliding off a window that moved: falls from rest, lands on the ground.</summary>
        public void AddFalling(float x, float y, float r)
        {
            var f = new Flake();
            f.Puff = true;
            f.X = x; f.Y = y; f.R = r;
            f.Px = Rand.Range(-25, 25) * scale;
            f.Py = Rand.Range(0, 40) * scale;
            f.Life = 6f;
            f.Design = 0; f.AlphaIdx = 1; f.Depth = 1;
            Flakes.Add(f);
        }

        public float MaxH(Settings s) { return (6f + 64f * s.DriftDepth / 100f) * scale * (s.SceneSize / 100f); }

        public void Update(float dt, float t, float wind, Settings s, MouseInfo m, float ox, float oy, List<Ledge> ledges)
        {
            float speedF = SpeedFactor(s);
            // Density per screen area in DIPs, so a 4K panel at 150% isn't flooded with flakes.
            float area = W * (float)H / (scale * scale) / (1920f * 1080f);
            int target = (int)(area * Math.Pow(s.Amount / 100.0, 1.3) * 700);

            int count = 0;
            foreach (var f in Flakes) if (!f.Puff) count++;

            if (first)
            {
                for (int i = 0; i < target; i++) Spawn(s, wind, true);
                // Start with some snow already lying, so there's something to play with right away.
                if (s.Drifts)
                {
                    float seed = MaxH(s) * 0.4f;
                    for (int i = 0; i < Drift.H.Length; i++)
                        Drift.H[i] = seed * (0.75f + 0.25f * Noise.N1(i * 0.03f));
                }
                first = false;
            }
            else
            {
                float fallTime = H / (60f * speedF * scale);
                spawnAcc = Math.Min(spawnAcc + target * dt / fallTime, 5f);
                while (spawnAcc >= 1 && count < target) { Spawn(s, wind, false); spawnAcc -= 1; count++; }
            }

            float maxH = MaxH(s);

            // Mouse in local coordinates.
            bool mouseIn = false;
            float mx = 0, my = 0, mvx = 0, mvy = 0;
            if (m.Valid && s.Interact)
            {
                mx = m.X - ox; my = m.Y - oy; mvx = m.Vx; mvy = m.Vy;
                mouseIn = mx >= -40 && my >= -40 && mx < W + 40 && my < H + 40;
            }
            float pushR = 60f * scale, pushR2 = pushR * pushR;
            float sweepSpeed = 150f * scale;
            bool sweeping = mouseIn && !m.Ctrl && !Balls.Holding && (mvx * mvx + mvy * mvy) > sweepSpeed * sweepSpeed;

            float decay = (float)Math.Exp(-2.0 * dt);
            float gravity = 700f * scale;

            for (int i = Flakes.Count - 1; i >= 0; i--)
            {
                var f = Flakes[i];
                bool remove = false;

                if (f.Puff)
                {
                    f.Py += gravity * dt;
                    f.Px *= (float)Math.Exp(-0.8 * dt);
                    f.X += (f.Px + wind * scale * 0.3f) * dt;
                    float prevPy = f.Y;
                    f.Y += f.Py * dt;
                    f.Life -= dt;
                    if (s.Drifts && f.Py > 0 && LandOnLedge(f, prevPy, ox, oy, ledges)) remove = true;
                    else if (f.Py > 0 && f.X >= 0 && f.X < W && f.Y >= Ground - Drift.HeightAt(f.X))
                    {
                        if (s.Drifts) Drift.Add(f.X, f.Vol > 0 ? f.Vol : (float)Math.PI * f.R * f.R * 0.5f);
                        remove = true;
                    }
                    else if (f.Life < 0 || f.Y > H) remove = true;
                }
                else
                {
                    float sway = (float)Math.Cos(f.Phase + t * f.SwayFreq) * f.SwayAmp * scale;
                    float vx = wind * scale * (0.35f + 0.65f * f.Depth) + sway;
                    float vy = f.Fall * speedF * scale;

                    if (mouseIn)
                    {
                        float dx = f.X - mx, dy = f.Y - my, d2 = dx * dx + dy * dy;
                        if (d2 < pushR2)
                        {
                            float k = (1f - (float)Math.Sqrt(d2) / pushR) * Math.Min(1f, dt * 10f);
                            f.Px += (mvx * 0.9f - f.Px) * k;
                            f.Py += (mvy * 0.9f - f.Py) * k;
                        }
                    }
                    f.Px *= decay; f.Py *= decay;
                    float prevY = f.Y;
                    f.X += (vx + f.Px) * dt;
                    f.Y += (vy + f.Py) * dt;
                    f.Rot += f.RotSpeed * dt;

                    if (s.Drifts && f.Depth >= FarDepth && LandOnLedge(f, prevY, ox, oy, ledges)) remove = true;
                    else if (s.Drifts && f.Depth >= FarDepth && f.X >= 0 && f.X < W
                        && f.Y >= Ground - Drift.HeightAt(f.X) - f.R * 0.3f)
                    {
                        Drift.Add(f.X, (float)Math.PI * f.R * f.R * 0.5f);
                        remove = true;
                    }
                    else if (f.Y > Ground + f.R * 2) remove = true;
                    else if ((f.X < -80 * scale && vx < 0) || (f.X > W + 80 * scale && vx > 0)) remove = true;
                    else if (f.X < -1.5f * W || f.X > 2.5f * W) remove = true;
                }

                if (remove)
                {
                    int last = Flakes.Count - 1;
                    Flakes[i] = Flakes[last];
                    Flakes.RemoveAt(last);
                }
            }

            if (s.Drifts)
            {
                Drift.Update(dt, t, maxH, wind, scale);
                if (sweeping)
                {
                    float removed = Drift.Carve(mx, my, 18f * scale, Ground);
                    int puffs = Math.Min(40, (int)(removed / (Drift.Cw * 2f)));
                    for (int p = 0; p < puffs; p++)
                        SpawnPuff(mx + Rand.Range(-10, 10) * scale, Ground - Drift.HeightAt(mx) - 2, mvx, mvy);

                    // The same broom works on the snow on top of windows.
                    if (ledges != null)
                    {
                        float gx = mx + ox, gy = my + oy;
                        foreach (var l in ledges)
                        {
                            if (gx < l.Left - 20f * scale || gx > l.Left + l.Width + 20f * scale) continue;
                            if (gy < l.Top - 80f * scale || gy > l.Top + 20f * scale) continue;
                            float got = l.Drift.Carve(gx - l.Left, gy, 18f * scale, l.Top);
                            int lp = Math.Min(40, (int)(got / (l.Drift.Cw * 2f)));
                            float top = l.Top - oy - l.Drift.HeightAt(gx - l.Left) - 2;
                            for (int p = 0; p < lp; p++) SpawnPuff(mx + Rand.Range(-10, 10) * scale, top, mvx, mvy);
                        }
                    }
                }
                float maxR = 28f * scale + maxH * 0.4f;
                // Ctrl+click on the snow gun moves the gun instead of grabbing snow.
                bool gunGrab = Gun.Dragging || (m.Ctrl && Gun.HitTest(mx, my, Ground, scale * s.SceneSize / 100f));
                Balls.Update(dt, Drift, Ground, mouseIn, mx, my, mvx, mvy, m.Ctrl && !gunGrab, m.Button && !gunGrab, sweepSpeed, maxR,
                    ledges, ox, oy);
            }
            else { Drift.Clear(); Balls.Clear(); }

            float mk = scale * s.SceneSize / 100f;
            Plow.Update(dt, this, W, mk);
            AutoPlow(dt, s, mk);
            Gun.Update(dt, this, m.Valid && m.X - ox >= 0 && m.X - ox < W && m.Y - oy >= 0 && m.Y - oy < H,
                m.X - ox, m.Y - oy, mk, s.GunPower, m.Ctrl, m.Button);
        }

        /// <summary>Lands the flake on a window's top edge if it crossed the snow surface there this frame.</summary>
        static bool LandOnLedge(Flake f, float prevY, float ox, float oy, List<Ledge> ledges)
        {
            if (ledges == null) return false;
            float gx = f.X + ox, gy = f.Y + oy, gy0 = prevY + oy;
            foreach (var l in ledges)
            {
                int i = l.CellAt(gx);
                if (i < 0 || !l.Visible[i]) continue;
                float surface = l.Top - l.Drift.H[i] - f.R * 0.3f;
                if (gy0 < surface && gy >= surface)
                {
                    l.Drift.Add(gx - l.Left, f.Vol > 0 ? f.Vol : (float)Math.PI * f.R * f.R * 0.5f);
                    return true;
                }
            }
            return false;
        }

        public void DrawFlakes(Canvas c, bool far)
        {
            foreach (var f in Flakes)
            {
                bool isFar = !f.Puff && f.Depth < FarDepth;
                if (isFar != far) continue;
                float rot = f.Rot % 60f;
                if (rot < 0) rot += 60f;
                int ri = Math.Min(FlakeArt.Rots - 1, (int)(rot / (60f / FlakeArt.Rots)));
                int sz = (int)Math.Round(f.Design == 0 ? f.R * 2.6f : f.R * 2.4f);
                var spr = FlakeArt.Get(f.Design, ri, f.AlphaIdx, sz);
                c.Blit(spr, (int)(f.X - spr.W / 2f), (int)(f.Y - spr.H / 2f));
            }
        }
    }
}
