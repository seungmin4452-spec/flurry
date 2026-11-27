using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Flurry
{
    /// <summary>
    /// Pre-rendered snowflake sprites: designs x rotation steps x two opacities.
    /// Crystals have six-fold symmetry, so rotation only needs to cover 0..60 degrees.
    /// </summary>
    static class FlakeArt
    {
        public const int Designs = 6, Rots = 6, Px = 48;
        public static Bitmap[, ,] Sprites;

        static readonly System.Collections.Generic.Dictionary<int, Sprite> sized =
            new System.Collections.Generic.Dictionary<int, Sprite>();

        /// <summary>
        /// The sprite pre-scaled to an exact pixel size, so drawing is a plain unscaled blit
        /// (GDI+'s scaling path is many times slower).
        /// </summary>
        public static Sprite Get(int design, int rot, int alpha, int size)
        {
            if (size < 2) size = 2;
            if (size > 96) size = 96;
            int key = ((design * Rots + rot) * 2 + alpha) * 128 + size;
            Sprite sp;
            if (sized.TryGetValue(key, out sp)) return sp;
            var b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            b.SetResolution(96, 96);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(Sprites[design, rot, alpha], new Rectangle(0, 0, size, size));
            }
            sp = new Sprite(b);
            b.Dispose();
            sized[key] = sp;
            return sp;
        }

        public static void Build()
        {
            Sprites = new Bitmap[Designs, Rots, 2];
            for (int d = 0; d < Designs; d++)
                for (int r = 0; r < Rots; r++)
                {
                    Sprites[d, r, 0] = Make(d, r * (60f / Rots), 0.55f);
                    Sprites[d, r, 1] = Make(d, r * (60f / Rots), 1f);
                }
        }

        static Bitmap Make(int design, float rotDeg, float opacity)
        {
            var b = new Bitmap(Px, Px, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TranslateTransform(Px / 2f, Px / 2f);
                g.RotateTransform(rotDeg);
                int a = (int)(255 * opacity);
                if (design == 0)
                {
                    // Soft round flake: faint dark halo (so it reads on white windows) under a white core.
                    FillSoft(g, Px / 2f - 1, Color.FromArgb((int)(55 * opacity), 50, 70, 100), 0.2f);
                    FillSoft(g, Px / 2f - 9, Color.FromArgb(a, 255, 255, 255), 0.45f);
                }
                else
                {
                    float R = Px / 2f - 4;
                    using (var shadow = new Pen(Color.FromArgb((int)(70 * opacity), 40, 60, 90), 4.5f))
                    {
                        shadow.StartCap = shadow.EndCap = LineCap.Round;
                        DrawCrystal(g, design, R, shadow);
                    }
                    using (var white = new Pen(Color.FromArgb(a, 255, 255, 255), 2.4f))
                    {
                        white.StartCap = white.EndCap = LineCap.Round;
                        DrawCrystal(g, design, R, white);
                    }
                }
            }
            return b;
        }

        static void FillSoft(Graphics g, float r, Color c, float focus)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(-r, -r, 2 * r, 2 * r);
                using (var pb = new PathGradientBrush(path))
                {
                    pb.CenterColor = c;
                    pb.SurroundColors = new[] { Color.FromArgb(0, c) };
                    pb.FocusScales = new PointF(focus, focus);
                    g.FillPath(pb, path);
                }
            }
        }

        static void DrawCrystal(Graphics g, int d, float R, Pen p)
        {
            for (int arm = 0; arm < 6; arm++)
            {
                var state = g.Save();
                g.RotateTransform(arm * 60f);
                g.DrawLine(p, 0, 0, 0, -R);
                switch (d)
                {
                    case 1: // simple star with small forks
                        g.DrawLine(p, 0, -R * 0.6f, -R * 0.2f, -R * 0.8f);
                        g.DrawLine(p, 0, -R * 0.6f, R * 0.2f, -R * 0.8f);
                        break;
                    case 2: // fern: three branch pairs shrinking outwards
                        for (int k = 1; k <= 3; k++)
                        {
                            float y = -R * (0.2f + 0.2f * k);
                            float l = R * (0.34f - 0.07f * k);
                            g.DrawLine(p, 0, y, -l, y - l * 0.85f);
                            g.DrawLine(p, 0, y, l, y - l * 0.85f);
                        }
                        break;
                    case 3: // plate: arms with tiny tips (hexagon drawn below)
                        g.DrawLine(p, 0, -R * 0.85f, -R * 0.12f, -R * 0.97f);
                        g.DrawLine(p, 0, -R * 0.85f, R * 0.12f, -R * 0.97f);
                        break;
                    case 4: // crossbar and V tip
                        g.DrawLine(p, -R * 0.22f, -R * 0.45f, R * 0.22f, -R * 0.45f);
                        g.DrawLine(p, 0, -R * 0.78f, -R * 0.22f, -R);
                        g.DrawLine(p, 0, -R * 0.78f, R * 0.22f, -R);
                        break;
                    case 5: // dendrite: long branches with their own twigs
                        g.DrawLine(p, 0, -R * 0.4f, -R * 0.38f, -R * 0.72f);
                        g.DrawLine(p, 0, -R * 0.4f, R * 0.38f, -R * 0.72f);
                        g.DrawLine(p, -R * 0.2f, -R * 0.57f, -R * 0.12f, -R * 0.75f);
                        g.DrawLine(p, R * 0.2f, -R * 0.57f, R * 0.12f, -R * 0.75f);
                        break;
                }
                g.Restore(state);
            }
            if (d == 3)
            {
                var pts = new PointF[6];
                for (int i = 0; i < 6; i++)
                {
                    double ang = (i * 60 + 30) * System.Math.PI / 180.0;
                    pts[i] = new PointF((float)(System.Math.Cos(ang) * R * 0.42), (float)(System.Math.Sin(ang) * R * 0.42));
                }
                g.DrawPolygon(p, pts);
            }
        }
    }
}
