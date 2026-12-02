using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Flurry
{
    /// <summary>
    /// One full-monitor, click-through, per-pixel-alpha layered window. GDI+ draws straight
    /// into a DIB section that is handed to UpdateLayeredWindow each frame.
    /// </summary>
    class Overlay : NativeWindow, IDisposable
    {
        readonly Rectangle bounds;
        public Rectangle Bounds { get { return bounds; } }
        public float Scale { get { return scale; } }
        public bool Drawing { get { return !hidden && !behind; } }
        public IntPtr BehindOf { get { return behind ? behindOf : IntPtr.Zero; } }
        public bool LastPresentOk = true;
        public int LastPresentError;

        /// <summary>Routes a snowball leaving this monitor: (from, ball, localX, localY, held) -> taken?</summary>
        public Func<Overlay, Snowball, float, float, bool, bool> BallHandOff;

        public void AdoptBall(Snowball b, float x, float y, float k, bool held) { sim.Balls.Adopt(b, x, y, k, held); }
        public readonly IntPtr HMon;
        public Rectangle WorkArea;
        readonly int index;
        readonly float scale;
        readonly int W, H;

        IntPtr memDC, hDib, oldBmp, bits;
        Bitmap bmp;
        Graphics g;

        readonly SnowSim sim;
        readonly LightString lights = new LightString();
        readonly Scenery scenery = new Scenery();
        readonly Sleigh sleigh;
        float santaWait;
        bool hidden;

        public Overlay(Screen screen, int index, Settings s)
        {
            this.index = index;
            bounds = screen.Bounds;
            WorkArea = screen.WorkingArea;
            W = Bounds.Width; H = Bounds.Height;
            HMon = Native.MonitorFromPoint(new Native.POINT(Bounds.X + W / 2, Bounds.Y + H / 2), Native.MONITOR_DEFAULTTONEAREST);
            scale = Native.DpiScale(HMon);

            CreateSurface();
            sim = new SnowSim(W, H, scale, GroundY());
            sleigh = new Sleigh(scale);
            santaWait = Rand.Range(2f, 5f) + index * 3f; // Santa shows up right after start
            RebuildDecor(s);
            sim.Balls.HandOff = delegate(Snowball b, float x, float y, bool held)
            {
                var h = BallHandOff;
                return h != null && h(this, b, x, y, held);
            };

            var cp = new CreateParams();
            cp.Caption = "Flurry overlay";
            cp.Style = Native.WS_POPUP;
            cp.ExStyle = Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW
                         | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
            cp.X = Bounds.X; cp.Y = Bounds.Y; cp.Width = W; cp.Height = H;
            CreateHandle(cp);

            g.Clear(Color.Transparent);
            Present();
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
        }

        /// <summary>Snow settles on the top edge of a bottom taskbar, otherwise on the screen's bottom edge.</summary>
        float GroundY() { return WorkArea.Bottom - Bounds.Top; }
        float TopY() { return WorkArea.Top - Bounds.Top; }

        void CreateSurface()
        {
            var bi = new Native.BITMAPINFOHEADER();
            bi.biSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bi.biWidth = W;
            bi.biHeight = -H; // top-down
            bi.biPlanes = 1;
            bi.biBitCount = 32;
            memDC = Native.CreateCompatibleDC(IntPtr.Zero);
            hDib = Native.CreateDIBSection(memDC, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (hDib == IntPtr.Zero) throw new InvalidOperationException("CreateDIBSection failed");
            oldBmp = Native.SelectObject(memDC, hDib);
            bmp = new Bitmap(W, H, W * 4, PixelFormat.Format32bppPArgb, bits);
            bmp.SetResolution(96, 96); // same as the sprites, so DrawImageUnscaled is a 1:1 blit
            g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            canvas = new Canvas(bits, W, H, g);
        }

        Canvas canvas;

        public void RebuildDecor(Settings s)
        {
            lights.Build(W, TopY(), scale, s);
            scenery.Build(W, scale, s, index);
        }

        public void SetWorkArea(Rectangle wa, Settings s)
        {
            if (wa == WorkArea) return;
            WorkArea = wa;
            sim.Ground = GroundY();
            RebuildDecor(s);
        }

        public bool Hidden { get { return hidden; } }

        /// <summary>Falling snow shed by a window, given in global coordinates.</summary>
        public void AddFalling(float gx, float gy, float r)
        {
            sim.AddFalling(gx - Bounds.X, gy - Bounds.Y, r);
        }

        bool behind;
        IntPtr behindOf;

        /// <summary>
        /// A fullscreen app is on this monitor: drop out of the topmost band and sit just below
        /// that app, and stop drawing (nobody can see it). Restores topmost when it goes away.
        /// </summary>
        public void SetBehind(IntPtr fullscreenWindow)
        {
            bool want = fullscreenWindow != IntPtr.Zero;
            if (want && behind && fullscreenWindow == behindOf) return;
            behindOf = fullscreenWindow;
            if (want)
            {
                const uint f = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
                if (!behind) Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, f);
                Native.SetWindowPos(Handle, fullscreenWindow, 0, 0, 0, 0, f);
                behind = true;
            }
            else if (behind)
            {
                behind = false;
                KeepOnTop();
            }
        }

        public void SetHidden(bool hide)
        {
            if (hide == hidden) return;
            hidden = hide;
            Native.ShowWindow(Handle, hide ? Native.SW_HIDE : Native.SW_SHOWNOACTIVATE);
        }

        /// <summary>Sends a snowplow across this monitor's taskbar.</summary>
        public void CallPlow(Settings s)
        {
            if (sim.Plow.Active) return;
            sim.Plow.Start(W, Rand.F() < 0.5f ? 1 : -1, scale * s.SceneSize / 100f);
        }

        /// <summary>Sends Santa's sleigh across this monitor.</summary>
        public void CallSanta(Settings s)
        {
            if (sleigh.Active || hidden || behind) return;
            sleigh.Start(W, H, TopY(), scale * s.SceneSize / 100f);
        }

        readonly List<Gift> gifts = new List<Gift>();
        const int MaxGifts = 3; // presents shaken out of a caught Santa pile up to this many
        int lastDownMs, lastDownX, lastDownY;

        public bool HasGift { get { return gifts.Count > 0; } }

        /// <summary>Raised when the present here is double-clicked (opened).</summary>
        public Action<Overlay> GiftOpened;

        /// <summary>Santa drops a present, if he is flying over the middle of this monitor right now.</summary>
        public bool TryDropGift(Settings s)
        {
            if (gifts.Count > 0 || !Drawing || !sleigh.Flying) return false;
            if (sleigh.X < W * 0.15f || sleigh.X > W * 0.85f) return false;
            var p = sleigh.Sack;
            gifts.Add(new Gift(p.X, p.Y, sleigh.Vx * 0.35f, scale, scale * s.SceneSize / 100f));
            return true;
        }

        /// <summary>Santa was caught by the mouse: a present falls out of the sack.</summary>
        void ShakeOutGift(Settings s)
        {
            if (gifts.Count >= MaxGifts) return;
            var p = sleigh.Sack;
            gifts.Add(new Gift(p.X, p.Y, Rand.Range(-60f, 60f) * scale, scale, scale * s.SceneSize / 100f));
        }

        /// <summary>Where the present rests: on top of the snow, sunk in a little.</summary>
        float GiftGround(Gift gift)
        {
            float x = M.Clamp(gift.X, 0, W - 1);
            return GroundY() - sim.Drift.HeightAt(x) * 0.6f;
        }

        Gift GiftAt(float x, float y)
        {
            for (int i = gifts.Count - 1; i >= 0; i--) if (gifts[i].HitTest(x, y)) return gifts[i];
            return null;
        }

        void OpenGift(Gift g0)
        {
            gifts.Remove(g0);
            for (int i = 0; i < 40; i++) // a burst of snow as the lid comes off
                sim.AddPuff(g0.X + Rand.Range(-8f, 8f) * scale, g0.Y - 14f * scale,
                    Rand.Range(-260f, 260f) * scale, -Rand.Range(150f, 480f) * scale, Rand.Range(1.2f, 2.6f) * scale, 0, 3f);
            var h = GiftOpened;
            if (h != null) h(this);
        }

        public void SetGun(bool on, Settings s, float cursorGlobalX)
        {
            if (on) sim.Gun.Start(W, cursorGlobalX - Bounds.X, scale * s.SceneSize / 100f);
            else sim.Gun.On = false;
        }

        bool clickable, overGift, overSleigh;
        Settings lastSettings;

        /// <summary>Normally every click passes through; while grabbing a snowball the overlay takes them.</summary>
        void SetClickable(bool on)
        {
            if (on == clickable || Handle == IntPtr.Zero) return;
            clickable = on;
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            ex = on ? ex & ~Native.WS_EX_TRANSPARENT : ex | Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex);
            if (!on) Native.ReleaseCapture();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
            const int WM_SETCURSOR = 0x0020;
            if (m.Msg == WM_SETCURSOR && (overGift || overSleigh || sleigh.Held)) { Cursor.Current = Cursors.Hand; m.Result = (IntPtr)1; return; }
            if (m.Msg == WM_LBUTTONDOWN && overGift)
            {
                // Double-click on the present opens it (timed by hand: the window class has no CS_DBLCLKS).
                int lp = (int)(long)m.LParam;
                int mx = (short)(lp & 0xFFFF), my = (short)((lp >> 16) & 0xFFFF);
                int now = Environment.TickCount;
                var dbl = SystemInformation.DoubleClickSize;
                bool second = now - lastDownMs <= SystemInformation.DoubleClickTime
                    && Math.Abs(mx - lastDownX) <= dbl.Width && Math.Abs(my - lastDownY) <= dbl.Height;
                lastDownMs = second ? 0 : now; lastDownX = mx; lastDownY = my;
                var hit = second ? GiftAt(mx, my) : null;
                if (hit != null) OpenGift(hit);
                return;
            }
            if (m.Msg == WM_LBUTTONDOWN && overSleigh && lastSettings != null)
            {
                // Catching Santa: he stops, struggles, and a present falls out of the sack.
                int lp = (int)(long)m.LParam;
                sleigh.Grab((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                if (sleigh.Held) ShakeOutGift(lastSettings);
                Native.SetCapture(Handle);
                return;
            }
            if (m.Msg == WM_LBUTTONDOWN) { Native.SetCapture(Handle); return; } // keep the drag ours
            if (m.Msg == WM_LBUTTONUP) { Native.ReleaseCapture(); return; }
            base.WndProc(ref m);
        }

        public void KeepOnTop()
        {
            if (hidden || behind) return;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        public void Tick(float dt, float t, float wind, Settings s, MouseInfo mouse, bool reducedMotion,
            List<Ledge> ledges, float ledgeMaxH)
        {
            if (hidden || behind) { sleigh.Release(); SetClickable(false); return; }
            lastSettings = s;
            long t0 = Prof.Now();
            sim.Update(dt, t, wind, s, mouse, Bounds.X, Bounds.Y, ledges);

            // Take mouse clicks only while Ctrl+click could grab a snowball here, or one is held.
            bool want = false;
            if (s.Interact && s.Drifts && mouse.Valid)
            {
                float lx = mouse.X - Bounds.X, ly = mouse.Y - Bounds.Y, mk0 = scale * s.SceneSize / 100f;
                want = sim.Balls.Holding || sim.Gun.Dragging
                    || (mouse.Ctrl && (sim.Balls.CanGrabAt(sim.Drift, GroundY(), lx, ly) || sim.Gun.HitTest(lx, ly, GroundY(), mk0)));
            }
            // ...or while the cursor is on Santa's present, so it can be double-clicked.
            float mx = mouse.X - Bounds.X, my = mouse.Y - Bounds.Y;
            overGift = mouse.Valid && !sim.Balls.Holding && GiftAt(mx, my) != null;
            // ...or while it is on Santa's sleigh, so he can be caught (and held while the button is down).
            if (sleigh.Held)
            {
                if (mouse.Valid && mouse.Button) sleigh.Hold(mx, my, H);
                else sleigh.Release();
            }
            overSleigh = s.Interact && mouse.Valid && !want && !overGift && !sim.Balls.Holding && sleigh.HitTest(mx, my);
            SetClickable(want || overGift || overSleigh || sleigh.Held);
            if (s.Lights) lights.Update(dt, t, wind, mouse, Bounds.X, Bounds.Y, s.Interact);
            // Santa keeps flying back and forth, with a short pause off screen between passes.
            if (s.Santa && !sleigh.Active)
            {
                santaWait -= dt;
                if (santaWait <= 0) { CallSanta(s); santaWait = Rand.Range(3f, 8f); }
            }
            sleigh.Update(dt);
            foreach (var gf in gifts) gf.Update(dt, GiftGround(gf));
            long t1 = Prof.Now();

            canvas.BeginFrame();
            long t2 = Prof.Now();
            float ground = GroundY();
            sim.DrawFlakes(canvas, true);
            if (s.Scenery) scenery.Draw(canvas, ground, t, !reducedMotion);
            if (s.Drifts)
            {
                sim.Drift.Draw(canvas.Gdi, ground, scale);
                foreach (var l in ledges)
                {
                    float lx = l.Left - Bounds.X, ly = l.Top - Bounds.Y;
                    if (lx > W || lx + l.Width < 0 || ly < 0 || ly > H) continue;
                    l.Drift.Draw(canvas.Gdi, ly, l.Scale, lx);
                    float band = ledgeMaxH * l.Scale * 1.2f + 4f;
                    canvas.MarkDirty(new Rectangle((int)lx - 2, (int)(ly - band), l.Width + 4, (int)(band + 8f * l.Scale)));
                }
            }
            if (s.Drifts) sim.Balls.Draw(canvas);
            float mk = scale * s.SceneSize / 100f;
            sim.Gun.Draw(canvas, ground, mk);
            sim.Plow.Draw(canvas, ground, mk);
            foreach (var gf in gifts) gf.Draw(canvas);
            sleigh.Draw(canvas);
            sim.DrawFlakes(canvas, false);
            if (s.Lights) lights.Draw(canvas, s.LightAnim, reducedMotion);

            // GDI+ drawing isn't tracked rect by rect: mark the bands it can touch.
            if (s.Scenery || s.Drifts)
            {
                float k = scale * s.SceneSize / 100f;
                float above = Math.Max(s.Drifts ? sim.MaxH(s) * 1.2f + 4f : 0f, s.Scenery ? 95f * k : 0f);
                int top = (int)(ground - above);
                canvas.MarkDirty(new Rectangle(0, top, W, (int)(ground + 8f * scale) - top));
            }
            if (s.Lights)
            {
                int top = (int)TopY();
                canvas.MarkDirty(new Rectangle(0, top, W, (int)lights.Bottom - top + 2));
            }
            canvas.EndFrame();
            long t3 = Prof.Now();
            Present();
            long t4 = Prof.Now();
            Prof.Add(index, W + "x" + H, t1 - t0, t2 - t1, t3 - t2, t4 - t3);
        }

        void Present()
        {
            g.Flush(FlushIntention.Sync);
            var dst = new Native.POINT(Bounds.X, Bounds.Y);
            var size = new Native.SIZE(W, H);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION();
            blend.BlendOp = 0; // AC_SRC_OVER
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = 1; // AC_SRC_ALPHA
            LastPresentOk = Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDC, ref src, 0, ref blend, Native.ULW_ALPHA);
            if (!LastPresentOk) LastPresentError = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero) DestroyHandle();
            if (g != null) { g.Dispose(); g = null; }
            if (bmp != null) { bmp.Dispose(); bmp = null; }
            if (memDC != IntPtr.Zero)
            {
                Native.SelectObject(memDC, oldBmp);
                Native.DeleteObject(hDib);
                Native.DeleteDC(memDC);
                memDC = IntPtr.Zero;
            }
        }
    }
}
