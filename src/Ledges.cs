using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Flurry
{
    /// <summary>Snow resting on the top edge of one ordinary window. Coordinates are global screen pixels.</summary>
    class Ledge
    {
        public IntPtr Hwnd;
        public int Left, Top, Width;
        public float Scale;
        public Drift Drift;
        public bool[] Visible; // per drift cell: not covered by a window higher in the z-order
        public bool Seen;

        public int CellAt(float gx)
        {
            if (gx < Left || gx >= Left + Width) return -1;
            int i = (int)((gx - Left) / Drift.Cw);
            return i < Visible.Length ? i : -1;
        }
    }

    /// <summary>
    /// Finds the visible, non-maximized top-level windows every frame (EnumWindows walks them
    /// front to back) and keeps a snow ledge on each one's top edge. A window that moves,
    /// resizes, minimizes or closes drops its snow.
    /// </summary>
    class WindowLedges
    {
        readonly Dictionary<IntPtr, Ledge> map = new Dictionary<IntPtr, Ledge>();
        public readonly List<Ledge> Active = new List<Ledge>();
        readonly List<Rectangle> above = new List<Rectangle>();
        readonly HashSet<IntPtr> ignore = new HashSet<IntPtr>();
        readonly Native.EnumWindowsProc callback;
        readonly int ownPid;

        /// <summary>Also treat maximized windows like fullscreen ones (the overlay goes behind them).</summary>
        public bool BehindMaximized = true;

        /// <summary>Frontmost fullscreen (or maximized) window on each monitor, keyed by monitor bounds.</summary>
        public readonly Dictionary<Rectangle, IntPtr> Fullscreen = new Dictionary<Rectangle, IntPtr>();
        Rectangle[] monitors = new Rectangle[0];

        /// <summary>Monitor bounds, refreshed by the app when displays change (Screen.AllScreens is too slow per frame).</summary>
        public void SetMonitors(Rectangle[] bounds) { monitors = bounds; }

        /// <summary>Called with (globalX, globalY, radius) for every clump of snow that falls off.</summary>
        public Action<float, float, float> Shed;

        public WindowLedges()
        {
            callback = OnWindow;
            ownPid = System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        public void SetIgnored(IEnumerable<IntPtr> handles)
        {
            ignore.Clear();
            foreach (var h in handles) ignore.Add(h);
        }

        public void Refresh()
        {
            foreach (var l in map.Values) l.Seen = false;
            above.Clear();
            Active.Clear();
            Fullscreen.Clear();
            Native.EnumWindows(callback, IntPtr.Zero);

            var gone = new List<IntPtr>();
            foreach (var kv in map) if (!kv.Value.Seen) gone.Add(kv.Key);
            foreach (var h in gone) { ShedAll(map[h]); map.Remove(h); }
        }

        bool OnWindow(IntPtr h, IntPtr lp)
        {
            if (ignore.Contains(h) || !Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true;

            string cls = Native.ClassOf(h);
            if (cls == "Progman" || cls == "WorkerW") return true; // the desktop: nothing below matters

            Native.RECT r;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, 16) != 0
                && !Native.GetWindowRect(h, out r)) return true;
            var rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (rect.Width <= 0 || rect.Height <= 0) return true;

            CheckFullscreen(h, cls, rect);
            if (IsLedgeCandidate(h, cls, rect)) Track(h, rect);
            above.Add(rect);
            return true;
        }

        void CheckFullscreen(IntPtr h, string cls, Rectangle rect)
        {
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return;
            if (Native.IsOverlayLike(h)) return; // transparent overlays covering a screen are not fullscreen apps
            if (BehindMaximized && Native.IsZoomed(h))
            {
                var c = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
                foreach (var m in monitors)
                    if (m.Contains(c) && !Fullscreen.ContainsKey(m)) Fullscreen[m] = h;
                return;
            }
            int style = Native.GetWindowLong(h, Native.GWL_STYLE);
            if ((style & Native.WS_CAPTION) == Native.WS_CAPTION) return; // an ordinary window
            foreach (var m in monitors)
                if (rect.Contains(m) && !Fullscreen.ContainsKey(m)) Fullscreen[m] = h;
        }

        bool IsLedgeCandidate(IntPtr h, string cls, Rectangle rect)
        {
            if (cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "#32768") return false;
            if (Native.IsZoomed(h)) return false;
            int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return false;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == ownPid) return false;
            if (rect.Width < 150 || rect.Height < 80) return false;
            var p = new Point(rect.Left + rect.Width / 2, rect.Top);
            foreach (var m in monitors)
            {
                if (!m.Contains(p)) continue;
                if (rect.Top <= m.Top + 4) return false; // flush with the screen top: no room for snow
                if (rect.Width >= m.Width && rect.Height >= m.Height) return false; // fullscreen
                return true;
            }
            return false; // top edge is off every screen
        }

        void Track(IntPtr h, Rectangle rect)
        {
            Ledge l;
            if (map.TryGetValue(h, out l) && (l.Left != rect.Left || l.Top != rect.Top || l.Width != rect.Width))
            {
                ShedAll(l); // the window moved or resized: its snow falls off
                map.Remove(h);
                l = null;
            }
            if (l == null)
            {
                l = new Ledge();
                l.Hwnd = h; l.Left = rect.Left; l.Top = rect.Top; l.Width = rect.Width;
                l.Scale = Native.DpiScale(Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST));
                l.Drift = new Drift(rect.Width, l.Scale);
                l.Visible = new bool[l.Drift.H.Length];
                map[h] = l;
            }
            l.Seen = true;

            // Columns covered (just above the edge) by any window higher in the z-order hold no snow.
            for (int i = 0; i < l.Visible.Length; i++) l.Visible[i] = true;
            foreach (var a in above)
            {
                if (!(a.Top < rect.Top && a.Bottom > rect.Top - 2)) continue;
                int i0 = Math.Max(0, (int)Math.Floor((a.Left - rect.Left) / l.Drift.Cw));
                int i1 = Math.Min(l.Visible.Length - 1, (int)Math.Ceiling((a.Right - rect.Left) / l.Drift.Cw));
                for (int i = i0; i <= i1; i++) l.Visible[i] = false;
            }
            for (int i = 0; i < l.Visible.Length; i++) if (!l.Visible[i]) l.Drift.H[i] = 0;
            Active.Add(l);
        }

        void ShedAll(Ledge l)
        {
            var sh = Shed;
            if (sh == null) return;
            float carry = 0;
            float r = 1.8f * l.Scale;
            float clump = (float)Math.PI * r * r * 0.5f; // the volume one flake adds
            for (int i = 0; i < l.Drift.H.Length; i++)
            {
                carry += l.Drift.H[i] * l.Drift.Cw;
                while (carry >= clump * 2.5f)
                {
                    carry -= clump * 2.5f;
                    float x = l.Left + i * l.Drift.Cw;
                    sh(x, l.Top - l.Drift.H[i] * Rand.F(), r * Rand.Range(0.8f, 1.4f));
                }
            }
        }

        public void Update(float dt, float t, float maxH, float wind)
        {
            foreach (var l in Active)
            {
                l.Drift.Update(dt, t, maxH * l.Scale, wind, l.Scale);
                for (int i = 0; i < l.Visible.Length; i++) if (!l.Visible[i]) l.Drift.H[i] = 0;
            }
        }

        public void Clear()
        {
            foreach (var l in map.Values) l.Drift.Clear();
        }
    }
}
