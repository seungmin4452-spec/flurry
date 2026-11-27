// Generates assets\Flurry.ico: a blue rounded tile with a white snowflake, as PNG-compressed
// entries (16..256 px). Run by pack.ps1 only when the icon is missing.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static byte[] Render(int sz)
    {
        using (var b = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float r = sz * 0.22f, m = sz * 0.03f, w = sz - 2 * m;
                using (var path = new GraphicsPath())
                {
                    path.AddArc(m, m, r * 2, r * 2, 180, 90);
                    path.AddArc(m + w - r * 2, m, r * 2, r * 2, 270, 90);
                    path.AddArc(m + w - r * 2, m + w - r * 2, r * 2, r * 2, 0, 90);
                    path.AddArc(m, m + w - r * 2, r * 2, r * 2, 90, 90);
                    path.CloseFigure();
                    using (var br = new LinearGradientBrush(new RectangleF(0, 0, sz, sz),
                        Color.FromArgb(255, 70, 150, 245), Color.FromArgb(255, 25, 60, 150), 90f))
                        g.FillPath(br, path);
                }
                float k = sz / 32f;
                using (var p = new Pen(Color.White, Math.Max(1.2f, 2.4f * k)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.TranslateTransform(sz / 2f, sz / 2f);
                    for (int a = 0; a < 6; a++)
                    {
                        g.DrawLine(p, 0, 0, 0, -11.5f * k);
                        if (sz >= 24)
                        {
                            g.DrawLine(p, 0, -7 * k, -4 * k, -11 * k);
                            g.DrawLine(p, 0, -7 * k, 4 * k, -11 * k);
                        }
                        g.RotateTransform(60);
                    }
                }
            }
            using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    static void Main(string[] args)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var images = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++) images[i] = Render(sizes[i]);
        using (var f = new BinaryWriter(File.Create(args[0])))
        {
            f.Write((short)0); f.Write((short)1); f.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                f.Write((byte)0); f.Write((byte)0);
                f.Write((short)1); f.Write((short)32);
                f.Write(images[i].Length); f.Write(offset);
                offset += images[i].Length;
            }
            foreach (var img in images) f.Write(img);
        }
    }
}
