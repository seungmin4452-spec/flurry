// Build helper: copies the photos in img\ into a staging folder as files GDI+ can read, so they can
// be embedded in Flurry.exe. JPEG/PNG/BMP/GIF are copied as they are; anything else Windows can
// decode (WebP, HEIC, ...) is converted to PNG through WIC. Prints one staged path per line.
// Staged names say how the present treats each photo: "pin.NNN.ext" is always in the present (the
// deposit QR, "입금qr.*"); "yyyyMMddHHmmss.NNN.ext" carries the file's UTC modified time, so only
// photos added in the last week are picked.
//   PackImages.exe <imgDir> <outDir>
using System;
using System.IO;
using System.Windows.Media.Imaging;

static class PackImages
{
    static int Main(string[] args)
    {
        string src = args[0], dst = args[1];
        if (Directory.Exists(dst)) Directory.Delete(dst, true);
        Directory.CreateDirectory(dst);
        if (!Directory.Exists(src)) return 0;
        var files = Directory.GetFiles(src);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        int n = 0;
        foreach (var f in files)
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            bool pinned = Path.GetFileNameWithoutExtension(f).IndexOf("입금qr", StringComparison.OrdinalIgnoreCase) >= 0;
            string name = (pinned ? "pin" : File.GetLastWriteTimeUtc(f).ToString("yyyyMMddHHmmss")) + "." + n.ToString("D3");
            try
            {
                if (ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp" || ext == ".gif")
                {
                    string o = Path.Combine(dst, name + ext);
                    File.Copy(f, o);
                    Console.WriteLine(o);
                }
                else
                {
                    BitmapFrame frame;
                    using (var s = File.OpenRead(f))
                        frame = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(frame);
                    string o = Path.Combine(dst, name + ".png");
                    using (var s = File.Create(o)) enc.Save(s);
                    Console.WriteLine(o);
                }
                n++;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("skipped " + Path.GetFileName(f) + ": " + e.Message);
            }
        }
        return 0;
    }
}
