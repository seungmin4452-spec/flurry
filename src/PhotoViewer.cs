using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Flurry
{
    /// <summary>
    /// What's inside Santa's present: the photos embedded in Flurry.exe at build time (img\ folder,
    /// resources named "Flurry.Gift.*"). Click, Space or the arrow keys flip through them; Esc closes.
    /// </summary>
    class PhotoViewer : Form
    {
        readonly List<Image> photos;
        int index;

        public static bool HasPhotos { get { return Names().Count > 0; } }

        static List<string> Names()
        {
            var l = new List<string>();
            foreach (var n in Assembly.GetExecutingAssembly().GetManifestResourceNames())
                if (n.StartsWith("Flurry.Gift.", StringComparison.Ordinal)) l.Add(n);
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        static List<Image> LoadPhotos()
        {
            var list = new List<Image>();
            var asm = Assembly.GetExecutingAssembly();
            foreach (var n in Names())
            {
                try
                {
                    using (var st = asm.GetManifestResourceStream(n))
                    using (var ms = new MemoryStream())
                    {
                        st.CopyTo(ms);
                        ms.Position = 0;
                        using (var img = Image.FromStream(ms))
                        {
                            var bmp = new Bitmap(img);
                            Orient(img, bmp);
                            list.Add(bmp);
                        }
                    }
                }
                catch { /* skip a picture that can't be read */ }
            }
            return list;
        }

        /// <summary>Phone photos say which way is up in EXIF; GDI+ ignores it unless asked.</summary>
        static void Orient(Image src, Bitmap dst)
        {
            const int OrientationId = 0x0112;
            foreach (int id in src.PropertyIdList)
            {
                if (id != OrientationId) continue;
                int o = src.GetPropertyItem(id).Value[0];
                RotateFlipType f;
                switch (o)
                {
                    case 2: f = RotateFlipType.RotateNoneFlipX; break;
                    case 3: f = RotateFlipType.Rotate180FlipNone; break;
                    case 4: f = RotateFlipType.Rotate180FlipX; break;
                    case 5: f = RotateFlipType.Rotate90FlipX; break;
                    case 6: f = RotateFlipType.Rotate90FlipNone; break;
                    case 7: f = RotateFlipType.Rotate270FlipX; break;
                    case 8: f = RotateFlipType.Rotate270FlipNone; break;
                    default: return;
                }
                dst.RotateFlip(f);
                return;
            }
        }

        static PhotoViewer open;

        /// <summary>Opens the photos on the given monitor (or brings an open viewer forward).</summary>
        public static void ShowOn(Rectangle monitorWorkArea)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            var photos = LoadPhotos();
            if (photos.Count == 0)
            {
                MessageBox.Show("선물 상자가 비어 있어요.\n(빌드할 때 img 폴더에 사진을 넣어 주세요)", "산타의 선물");
                return;
            }
            open = new PhotoViewer(photos, monitorWorkArea);
            open.FormClosed += delegate { open = null; };
            open.Show();
            open.Activate();
        }

        PhotoViewer(List<Image> photos, Rectangle wa)
        {
            this.photos = photos;
            Text = "산타의 선물";
            BackColor = Color.Black;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            int w = (int)(wa.Width * 0.8), h = (int)(wa.Height * 0.85);
            Bounds = new Rectangle(wa.X + (wa.Width - w) / 2, wa.Y + (wa.Height - h) / 2, w, h);
            TopMost = true; // above the snow overlay
            Cursor = Cursors.Hand;
            MouseClick += delegate(object o, MouseEventArgs e) { Step(e.Button == MouseButtons.Right ? -1 : 1); };
            KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.PageUp) Step(-1);
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Space || e.KeyCode == Keys.PageDown || e.KeyCode == Keys.Enter) Step(1);
            };
            Resize += delegate { Invalidate(); };
        }

        void Step(int d)
        {
            index = (index + d + photos.Count) % photos.Count;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var img = photos[index];
            var area = ClientRectangle;
            float s = Math.Min((float)area.Width / img.Width, (float)area.Height / img.Height);
            float w = img.Width * s, h = img.Height * s;
            g.DrawImage(img, area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);

            if (photos.Count > 1)
            {
                string label = (index + 1) + " / " + photos.Count + "   (클릭 또는 → 다음, ← 이전, Esc 닫기)";
                using (var f = new Font("Malgun Gothic", 10f))
                {
                    var sz = g.MeasureString(label, f);
                    float x = (area.Width - sz.Width) / 2, y = area.Height - sz.Height - 12;
                    using (var bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                        g.FillRectangle(bg, x - 8, y - 4, sz.Width + 16, sz.Height + 8);
                    g.DrawString(label, f, Brushes.White, x, y);
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            foreach (var p in photos) p.Dispose();
            base.OnFormClosed(e);
        }
    }
}
