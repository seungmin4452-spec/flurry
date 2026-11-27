using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace Flurry
{
    /// <summary>A small premultiplied-ARGB image for the fast blitter.</summary>
    class Sprite
    {
        public readonly int W, H;
        public readonly uint[] Px;

        public Sprite(Bitmap b)
        {
            W = b.Width; H = b.Height;
            Px = new uint[W * H];
            var data = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < H; y++)
                {
                    var row = new int[W];
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, W);
                    Buffer.BlockCopy(row, 0, Px, y * W * 4, W * 4);
                }
            }
            finally { b.UnlockBits(data); }
        }
    }

    /// <summary>
    /// The overlay's pixel buffer. Small sprites are alpha-blended straight into memory (GDI+'s
    /// per-call overhead dominates for thousands of tiny images), larger shapes go through GDI+.
    /// Only what was drawn last frame is cleared, instead of the whole screen.
    /// </summary>
    unsafe class Canvas
    {
        public readonly int W, H;
        readonly uint* p;
        readonly Graphics g;
        bool gdiPending;
        List<Rectangle> dirty = new List<Rectangle>(), drawn = new List<Rectangle>();

        public Canvas(IntPtr bits, int w, int h, Graphics g)
        {
            p = (uint*)bits; W = w; H = h; this.g = g;
        }

        /// <summary>The GDI+ surface; anything drawn through it must also be covered by MarkDirty.</summary>
        public Graphics Gdi { get { gdiPending = true; return g; } }

        void Sync()
        {
            if (!gdiPending) return;
            g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            gdiPending = false;
        }

        public void MarkDirty(Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, W, H));
            if (r.Width > 0 && r.Height > 0) drawn.Add(r);
        }

        /// <summary>Clears what the previous frame drew.</summary>
        public void BeginFrame()
        {
            Sync();
            foreach (var r in dirty)
                for (int y = r.Top; y < r.Bottom; y++)
                {
                    uint* row = p + (long)y * W + r.Left;
                    for (int x = 0; x < r.Width; x++) row[x] = 0;
                }
            dirty.Clear();
        }

        /// <summary>Call before presenting so every rect drawn this frame is remembered for the next clear.</summary>
        public void EndFrame()
        {
            Sync();
            var t = dirty; dirty = drawn; drawn = t;
            // 'dirty' now holds this frame's rects; 'drawn' is empty and collects the next frame's.
            drawn.Clear();
        }

        public void ClearAll()
        {
            Sync();
            for (long i = 0, n = (long)W * H; i < n; i++) p[i] = 0;
            dirty.Clear(); drawn.Clear();
        }

        public void Blit(Sprite s, int x, int y)
        {
            int x0 = Math.Max(0, x), y0 = Math.Max(0, y);
            int x1 = Math.Min(W, x + s.W), y1 = Math.Min(H, y + s.H);
            if (x0 >= x1 || y0 >= y1) return;
            Sync();
            drawn.Add(new Rectangle(x0, y0, x1 - x0, y1 - y0));
            fixed (uint* src0 = s.Px)
            {
                for (int yy = y0; yy < y1; yy++)
                {
                    uint* d = p + (long)yy * W + x0;
                    uint* sp = src0 + (yy - y) * s.W + (x0 - x);
                    for (int xx = x0; xx < x1; xx++, d++, sp++)
                    {
                        uint sv = *sp;
                        uint a = sv >> 24;
                        if (a == 0) continue;
                        if (a == 255) { *d = sv; continue; }
                        uint dv = *d;
                        uint inv = 256 - a;
                        // premultiplied "over": dst = src + dst * (1 - srcA), two channels at a time
                        uint rb = (((dv & 0x00FF00FFu) * inv) >> 8) & 0x00FF00FFu;
                        uint ag = (((dv >> 8) & 0x00FF00FFu) * inv) & 0xFF00FF00u;
                        *d = sv + rb + ag;
                    }
                }
            }
        }
    }
}
