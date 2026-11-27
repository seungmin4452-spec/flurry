using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Flurry
{
    class Settings
    {
        // Snow
        public int Amount = 50, Speed = 45, Size = 50, Wind = 55, Gusts = 40, DriftDepth = 50;
        public bool Drifts = true, Interact = true;
        // Decorations
        public bool Lights = true, Scenery = true, Santa = true;
        public int LightStyle = 0, LightAnim = 1, Palette = 0, SceneSize = 100;
        // General
        public int Fps = 30;
        public bool BehindMaximized = true;
        public bool AutoPlow = true;
        public bool AutoUpdate = true;
        public int GunPower = 50;

        public event EventHandler Changed;

        public void RaiseChanged()
        {
            var h = Changed;
            if (h != null) h(this, EventArgs.Empty);
        }

        static string Dir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Flurry");
        }

        static string FilePath() { return Path.Combine(Dir(), "settings.ini"); }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (File.Exists(FilePath()))
                {
                    foreach (var line in File.ReadAllLines(FilePath()))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        s.Set(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
                    }
                }
            }
            catch { /* corrupt or unreadable file: keep defaults */ }
            s.Validate();
            return s;
        }

        void Set(string k, string v)
        {
            int i;
            int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i);
            bool b = v == "1";
            switch (k)
            {
                case "Amount": Amount = i; break;
                case "Speed": Speed = i; break;
                case "Size": Size = i; break;
                case "Wind": Wind = i; break;
                case "Gusts": Gusts = i; break;
                case "DriftDepth": DriftDepth = i; break;
                case "Drifts": Drifts = b; break;
                case "Interact": Interact = b; break;
                case "Lights": Lights = b; break;
                case "Scenery": Scenery = b; break;
                case "Santa": Santa = b; break;
                case "LightStyle": LightStyle = i; break;
                case "LightAnim": LightAnim = i; break;
                case "Palette": Palette = i; break;
                case "SceneSize": SceneSize = i; break;
                case "Fps": Fps = i; break;
                case "BehindMaximized": BehindMaximized = b; break;
                case "AutoPlow": AutoPlow = b; break;
                case "AutoUpdate": AutoUpdate = b; break;
                case "GunPower": GunPower = i; break;
            }
        }

        static string B(bool v) { return v ? "1" : "0"; }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir());
                var l = new List<string>();
                l.Add("Amount=" + Amount);
                l.Add("Speed=" + Speed);
                l.Add("Size=" + Size);
                l.Add("Wind=" + Wind);
                l.Add("Gusts=" + Gusts);
                l.Add("DriftDepth=" + DriftDepth);
                l.Add("Drifts=" + B(Drifts));
                l.Add("Interact=" + B(Interact));
                l.Add("Lights=" + B(Lights));
                l.Add("Scenery=" + B(Scenery));
                l.Add("Santa=" + B(Santa));
                l.Add("LightStyle=" + LightStyle);
                l.Add("LightAnim=" + LightAnim);
                l.Add("Palette=" + Palette);
                l.Add("SceneSize=" + SceneSize);
                l.Add("Fps=" + Fps);
                l.Add("BehindMaximized=" + B(BehindMaximized));
                l.Add("AutoPlow=" + B(AutoPlow));
                l.Add("AutoUpdate=" + B(AutoUpdate));
                l.Add("GunPower=" + GunPower);
                File.WriteAllLines(FilePath(), l.ToArray());
            }
            catch { /* settings are a convenience; never crash over them */ }
        }

        static int C(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

        void Validate()
        {
            Amount = C(Amount, 0, 100); Speed = C(Speed, 0, 100); Size = C(Size, 0, 100);
            Wind = C(Wind, 0, 100); Gusts = C(Gusts, 0, 100); DriftDepth = C(DriftDepth, 0, 100);
            LightStyle = C(LightStyle, 0, 2); LightAnim = C(LightAnim, 0, 4); Palette = C(Palette, 0, 3);
            SceneSize = C(SceneSize, 100, 300);
            GunPower = C(GunPower, 0, 100);
            Fps = Fps >= 60 ? 60 : 30;
        }
    }
}
