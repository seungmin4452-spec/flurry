using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Flurry
{
    /// <summary>
    /// What's inside Santa's present: one photo, picked at random from those added in the last week
    /// (downloaded from the "photos" release, see PhotoSync, or else embedded in Flurry.exe at build
    /// time from img\), plus the deposit QR, which is always in the draw. A click, Esc, Enter or Space
    /// closes it.
    /// </summary>
    class PhotoViewer : Form
    {
        readonly List<Image> photos;
        const int index = 0; // the one photo in this present

        /// <summary>Only photos added in this many days go in the present (the deposit QR always does).</summary>
        const int RecentDays = 7;

        const string ResPrefix = "Flurry.Gift.", PinPrefix = ResPrefix + "pin.";

        /// <summary>
        /// Photos added in the last week: from the "photos" release (PhotoSync) when anything has been
        /// downloaded from it, otherwise from those embedded at build time. The embedded deposit QR is
        /// always added. Entries are file paths, or resource names starting with "Flurry.Gift.".
        /// </summary>
        static List<string> Names()
        {
            DateTime since = DateTime.UtcNow.AddDays(-RecentDays);
            var res = Assembly.GetExecutingAssembly().GetManifestResourceNames();
            var l = new List<string>();
            if (PhotoSync.Photos().Count > 0) l.AddRange(PhotoSync.Photos(since));
            else
            {
                foreach (var n in res)
                    if (n.StartsWith(ResPrefix, StringComparison.Ordinal) && !n.StartsWith(PinPrefix, StringComparison.Ordinal)
                        && EmbeddedTime(n) >= since) l.Add(n);
            }
            foreach (var n in res)
                if (n.StartsWith(PinPrefix, StringComparison.Ordinal)) l.Add(n);
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        /// <summary>When an embedded photo was added (its name is "Flurry.Gift.yyyyMMddHHmmss.NNN.ext", UTC).</summary>
        static DateTime EmbeddedTime(string res)
        {
            string s = res.Substring(ResPrefix.Length);
            int dot = s.IndexOf('.');
            DateTime t;
            if (dot > 0 && DateTime.TryParseExact(s.Substring(0, dot), "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return t;
            return DateTime.MinValue;
        }

        static string lastPick;

        /// <summary>One photo picked at random (not the same one as last time, when there's a choice).</summary>
        static List<Image> LoadPhotos()
        {
            var list = new List<Image>();
            var asm = Assembly.GetExecutingAssembly();
            var names = Names();
            if (names.Count == 0) return list;
            int pick = Rand.Int(names.Count);
            if (names.Count > 1 && names[pick] == lastPick) pick = (pick + 1 + Rand.Int(names.Count - 1)) % names.Count;
            // Start at the pick; if it can't be read, fall through to the next one.
            for (int j = 0; j < names.Count && list.Count == 0; j++)
            {
                int i = (pick + j) % names.Count;
                string n = names[i];
                lastPick = n;
                try
                {
                    using (var st = n.StartsWith(ResPrefix, StringComparison.Ordinal) ? asm.GetManifestResourceStream(n) : File.OpenRead(n))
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

        /// <summary>Opens a photo full screen on the given monitor (or brings an open viewer forward).</summary>
        public static void ShowOn(Rectangle monitor)
        {
            if (open != null && !open.IsDisposed) { open.Activate(); return; }
            var photos = LoadPhotos();
            if (photos.Count == 0)
            {
                PhotoSync.SyncAsync(); // maybe the photos just haven't been downloaded yet
                MessageBox.Show("선물 상자가 비어 있어요.\n(인터넷에 연결돼 있으면 잠시 뒤에 다시 열어 보세요)", "산타의 선물");
                return;
            }
            open = new PhotoViewer(photos, monitor);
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
            // Full screen on the monitor the present was on, over the taskbar and the snow overlay.
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = wa;
            TopMost = true;
            Cursor = Cursors.Hand;
            MouseClick += delegate { Close(); };
            KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Close();
            };
            Resize += delegate { Invalidate(); };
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

            {
                string label = "클릭하거나 Esc를 누르면 닫혀요";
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
