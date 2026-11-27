using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Flurry
{
    /// <summary>
    /// A present Santa drops from the sleigh. It tumbles down, lands on the taskbar snow, and sits
    /// there with a bobbing "double-click" bubble until it is opened. Coordinates are overlay-local;
    /// (X, Y) is the bottom centre of the box.
    /// </summary>
    class Gift
    {
        public float X, Y;
        float vx, vy, t, rot, spin;
        public bool Landed;
        readonly float k, scale;
        readonly Color box, ribbon;
        static Font font;
        static readonly string Hint = "더블클릭해서 열어 보세요!";

        static readonly Color[][] Looks =
        {
            new[] { Color.FromArgb(255, 210, 35, 45), Color.FromArgb(255, 245, 205, 70) },
            new[] { Color.FromArgb(255, 30, 140, 80), Color.FromArgb(255, 230, 40, 50) },
            new[] { Color.FromArgb(255, 50, 110, 210), Color.FromArgb(255, 250, 250, 250) },
        };

        public Gift(float x, float y, float vx, float scale, float k)
        {
            X = x; Y = y; this.vx = vx; this.scale = scale; this.k = k;
            spin = Rand.Range(-3f, 3f);
            var look = Looks[Rand.Int(Looks.Length)];
            box = look[0]; ribbon = look[1];
        }

        float Wd { get { return 28f * k; } }
        float Ht { get { return 24f * k; } }

        public void Update(float dt, float ground)
        {
            t += dt;
            if (Landed) { Y = ground; return; }
            vy = Math.Min(vy + 520f * scale * dt, 420f * scale);
            vx *= 1f - Math.Min(1f, dt * 0.8f);
            X += vx * dt + (float)Math.Sin(t * 3f) * 20f * scale * dt;
            Y += vy * dt;
            rot += spin * dt;
            if (Y >= ground)
            {
                Y = ground;
                if (vy > 200f * scale) { vy = -vy * 0.3f; spin *= -0.5f; } // one small bounce
                else { Landed = true; rot = 0; }
            }
        }

        public bool HitTest(float mx, float my)
        {
            float pad = 6f * k;
            return mx > X - Wd / 2 - pad && mx < X + Wd / 2 + pad && my > Y - Ht - 8f * k - pad && my < Y + pad;
        }

        public void Draw(Canvas c)
        {
            var g = c.Gdi;
            float w = Wd, h = Ht;

            // A soft golden glow once it has landed, so it is easy to spot.
            if (Landed)
            {
                float p = 0.5f + 0.5f * (float)Math.Sin(t * 3f);
                using (var glow = new SolidBrush(Color.FromArgb((int)(40 + 50 * p), 255, 220, 120)))
                    g.FillEllipse(glow, X - w, Y - h * 1.5f, w * 2, h * 2);
            }

            var saved = g.Transform;
            g.TranslateTransform(X, Y - h / 2);
            g.RotateTransform(rot * 57.29578f);
            using (var bb = new SolidBrush(box))
            using (var shade = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
            using (var rb = new SolidBrush(ribbon))
            using (var bow = new Pen(ribbon, 2.6f * k))
            {
                // Box, lid, ribbon cross, bow.
                g.FillRectangle(bb, -w / 2, -h / 2 + 5f * k, w, h - 5f * k);
                g.FillRectangle(shade, -w / 2, -h / 2 + 5f * k, w, 2.5f * k);
                g.FillRectangle(bb, -w / 2 - 2f * k, -h / 2, w + 4f * k, 6f * k);
                g.FillRectangle(rb, -2.5f * k, -h / 2, 5f * k, h);
                g.FillRectangle(rb, -w / 2, 2f * k, w, 4f * k);
                g.DrawEllipse(bow, -9f * k, -h / 2 - 7f * k, 8f * k, 7f * k);
                g.DrawEllipse(bow, 1f * k, -h / 2 - 7f * k, 8f * k, 7f * k);
                g.FillEllipse(rb, -2.5f * k, -h / 2 - 3f * k, 5f * k, 5f * k);
            }
            g.Transform = saved;
            saved.Dispose();

            int R = (int)(w * 1.2f);
            c.MarkDirty(new Rectangle((int)(X - R), (int)(Y - h * 1.8f), R * 2, (int)(h * 1.8f + 6f * k)));

            if (Landed) DrawHint(c, g);
        }

        void DrawHint(Canvas c, Graphics g)
        {
            if (font == null || Math.Abs(font.Size - 12f * k) > 0.5f)
            {
                if (font != null) font.Dispose();
                font = new Font("Malgun Gothic", 12f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            }
            var oldHint = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            SizeF ts = g.MeasureString(Hint, font);
            float bob = 3f * k * (float)Math.Sin(t * 4f);
            float bw = ts.Width + 14f * k, bh = ts.Height + 8f * k;
            float bx = M.Clamp(X - bw / 2, 2f, c.W - bw - 2f);
            float by = Y - Ht - 18f * k - bh + bob;

            using (var path = new GraphicsPath())
            {
                float r = 7f * k;
                path.AddArc(bx, by, r * 2, r * 2, 180, 90);
                path.AddArc(bx + bw - r * 2, by, r * 2, r * 2, 270, 90);
                path.AddArc(bx + bw - r * 2, by + bh - r * 2, r * 2, r * 2, 0, 90);
                path.AddArc(bx, by + bh - r * 2, r * 2, r * 2, 90, 90);
                path.CloseFigure();
                using (var fill = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                using (var edge = new Pen(Color.FromArgb(255, 210, 40, 50), 1.5f * k))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(edge, path);
                    // Little tail pointing down at the present.
                    var tail = new[] { new PointF(X - 6f * k, by + bh - 1), new PointF(X + 6f * k, by + bh - 1), new PointF(X, by + bh + 8f * k) };
                    g.FillPolygon(fill, tail);
                    g.DrawLine(edge, tail[0], tail[2]);
                    g.DrawLine(edge, tail[1], tail[2]);
                }
            }
            using (var tb = new SolidBrush(Color.FromArgb(255, 180, 25, 35)))
                g.DrawString(Hint, font, tb, bx + 7f * k, by + 4f * k);
            g.TextRenderingHint = oldHint;
            c.MarkDirty(new Rectangle((int)bx - 4, (int)(by - 4f * k) - 4, (int)bw + 8, (int)(bh + 14f * k) + 8));
        }
    }
}
