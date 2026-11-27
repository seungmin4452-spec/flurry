using System;
using System.Diagnostics;
using System.IO;

namespace Flurry
{
    /// <summary>Frame-timing log, enabled with FLURRY_DEBUG=1. Writes averages to %TEMP%\flurry.log every 5 s.</summary>
    static class Prof
    {
        static readonly bool on = Environment.GetEnvironmentVariable("FLURRY_DEBUG") == "1";
        static readonly double[,] sum = new double[8, 4];
        static readonly int[] frames = new int[8];
        static readonly string[] names = new string[8];
        static readonly Stopwatch since = Stopwatch.StartNew();

        public static long Now() { return on ? Stopwatch.GetTimestamp() : 0; }

        public static void Add(int mon, string name, long sim, long clear, long draw, long present)
        {
            if (!on || mon >= 8) return;
            double f = 1000.0 / Stopwatch.Frequency;
            sum[mon, 0] += sim * f; sum[mon, 1] += clear * f; sum[mon, 2] += draw * f; sum[mon, 3] += present * f;
            frames[mon]++; names[mon] = name;
            if (since.Elapsed.TotalSeconds < 5) return;
            since.Restart();
            try
            {
                using (var w = File.AppendText(Path.Combine(Path.GetTempPath(), "flurry.log")))
                    for (int i = 0; i < 8; i++)
                    {
                        if (frames[i] == 0) continue;
                        int n = frames[i];
                        w.WriteLine("{0:HH:mm:ss} mon{1} {2} fps={3:0.0} sim={4:0.00} clear={5:0.00} draw={6:0.00} present={7:0.00} ms",
                            DateTime.Now, i, names[i], n / 5.0, sum[i, 0] / n, sum[i, 1] / n, sum[i, 2] / n, sum[i, 3] / n);
                        frames[i] = 0;
                        for (int j = 0; j < 4; j++) sum[i, j] = 0;
                    }
            }
            catch { }
        }
    }
}
