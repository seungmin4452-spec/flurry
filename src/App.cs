using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Flurry
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Never die silently: show what went wrong and keep a log to send back.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object o, ThreadExceptionEventArgs e) { Report(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { Report(e.ExceptionObject as Exception); };

            if (Installer.Handle(args)) return; // installer / uninstaller run, nothing else to do

            bool created;
            using (var mutex = new Mutex(true, @"Local\Flurry.Snow.SingleInstance", out created))
            {
                if (!created)
                {
                    // Already running (maybe with its icon hidden under ^): ask it to open its settings.
                    EventWaitHandle show;
                    if (EventWaitHandle.TryOpenExisting(ShowEventName, out show)) { show.Set(); show.Dispose(); }
                    else MessageBox.Show("Flurry가 이미 실행 중이에요.\n화면 오른쪽 아래 ^ 안의 눈송이 아이콘을 확인하세요.", "Flurry");
                    return;
                }
                try
                {
                    Native.timeBeginPeriod(1);
                    Application.Run(new FlurryApp());
                }
                catch (Exception e) { Report(e); }
                GC.KeepAlive(mutex);
            }
        }

        public const string ShowEventName = @"Local\Flurry.Snow.ShowSettings";
        static bool reported;

        static void Report(Exception e)
        {
            if (reported || e == null) return;
            reported = true;
            string log = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Flurry-error.log");
            try
            {
                System.IO.File.AppendAllText(log, DateTime.Now + "  Flurry " + Installer.Version
                    + "  Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " x64" : " x86")
                    + "  .NET " + Environment.Version + Environment.NewLine + e + Environment.NewLine + Environment.NewLine);
            }
            catch { }
            MessageBox.Show("Flurry를 실행하다가 문제가 생겼어요.\n\n" + e.GetType().Name + ": " + e.Message +
                "\n\n자세한 내용이 아래 파일에 저장됐어요. 이 파일을 보내 주시면 고칠 수 있어요.\n" + log,
                "Flurry 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        }
    }

    class FlurryApp : ApplicationContext
    {
        readonly Settings s;
        readonly List<Overlay> overlays = new List<Overlay>();
        readonly NotifyIcon tray;
        readonly ToolStripMenuItem pauseItem;
        readonly System.Windows.Forms.Timer timer;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Wind wind = new Wind();
        readonly MouseInfo mouse = new MouseInfo();
        readonly WindowLedges ledges = new WindowLedges();
        readonly Icon iconOn, iconPaused;
        SettingsForm settingsForm;
        double last, frameTime = 1.0 / 30;
        float t, slowAcc = 99f;
        volatile bool locked;
        bool paused, displayChanged, decorChanged, reducedMotion;
        int lastMx, lastMy;
        bool haveLastMouse;

        public FlurryApp()
        {
            s = Settings.Load();
            FlakeArt.Build();
            BuildOverlays();
            ledges.Shed = OnShed;

            iconOn = MakeIcon(false);
            iconPaused = MakeIcon(true);
            var menu = new ContextMenuStrip();
            menu.Items.Add("설정...", null, delegate { ShowSettings(); });
            pauseItem = new ToolStripMenuItem("일시정지", null, delegate { TogglePause(); });
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("제설차 출동", null, delegate { foreach (var o in overlays) o.CallPlow(s); });
            menu.Items.Add("산타 부르기", null, delegate { CallSanta(); });
            gunItem = new ToolStripMenuItem("인공 제설기", null, delegate { ToggleGun(); });
            menu.Items.Add(gunItem);
            menu.Items.Add(new ToolStripSeparator());
            updateItem = new ToolStripMenuItem("업데이트 확인", null, delegate { OnUpdateItem(); });
            menu.Items.Add(updateItem);
            menu.Items.Add("진단 정보 복사", null, delegate { CopyDiagnostics(); });
            menu.Items.Add("종료", null, delegate { Quit(); });
            tray = new NotifyIcon();
            tray.Icon = iconOn;
            tray.Text = "Flurry - 바탕화면에 내리는 눈";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); };
            tray.Visible = true;
            tray.BalloonTipClicked += delegate { if (newVersion != null) InstallUpdate(); };

            invoker = new Control();
            invoker.CreateControl(); // for getting update results back onto the UI thread
            Updater.CleanUp();

            s.Changed += delegate { decorChanged = true; };
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 1; // ticks as fast as the system timer allows; OnTick paces frames itself
            timer.Tick += OnTick;
            last = clock.Elapsed.TotalSeconds;
            timer.Start();
        }

        ToolStripMenuItem gunItem;

        // ---- Updates (GitHub Releases) ----
        ToolStripMenuItem updateItem;
        Control invoker;
        string newVersion;
        bool checking;
        DateTime nextCheck = DateTime.Now.AddSeconds(20);
        /// <summary>Present photos come from the "photos" release (PhotoSync); checked every 5 minutes, first soon after start.</summary>
        DateTime nextPhotoSync = DateTime.Now.AddSeconds(10);

        /// <summary>Called once a second: check now and then (every 6 hours) when allowed.</summary>
        void MaybeCheckForUpdate()
        {
            if (!s.AutoUpdate || checking || newVersion != null || DateTime.Now < nextCheck) return;
            nextCheck = DateTime.Now.AddHours(6);
            CheckForUpdate(false);
        }

        void CheckForUpdate(bool manual)
        {
            if (checking) return;
            checking = true;
            Updater.CheckAsync(delegate(string v)
            {
                try
                {
                    invoker.BeginInvoke((MethodInvoker)delegate
                    {
                        checking = false;
                        if (v != null)
                        {
                            newVersion = v;
                            updateItem.Text = "새 버전 " + v + "로 업데이트";
                            updateItem.Font = new Font(updateItem.Font, FontStyle.Bold);
                            tray.ShowBalloonTip(10000, "Flurry 새 버전 " + v,
                                "여기를 누르면 업데이트해요. (트레이 메뉴에서도 할 수 있어요)", ToolTipIcon.Info);
                        }
                        else if (manual)
                            MessageBox.Show("지금 쓰는 " + Installer.Version + "이 최신 버전이에요.\n(인터넷에 연결돼 있지 않으면 확인하지 못할 수 있어요)", "Flurry");
                    });
                }
                catch { checking = false; } // app is closing
            });
        }

        void OnUpdateItem()
        {
            if (newVersion != null) InstallUpdate();
            else CheckForUpdate(true);
        }

        void InstallUpdate()
        {
            try
            {
                tray.ShowBalloonTip(5000, "Flurry", "새 버전 " + newVersion + "을 받는 중이에요...", ToolTipIcon.None);
                Updater.DownloadAndInstall(); // the new installer closes this app and starts the new one
            }
            catch (Exception e)
            {
                if (MessageBox.Show("업데이트하지 못했어요.\n" + e.Message + "\n\n다운로드 페이지를 열까요?", "Flurry",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    Process.Start(Updater.ReleasesPage);
            }
        }

        /// <summary>A snowball crossed a monitor edge: give it to the monitor on the other side, if there is one.</summary>
        bool HandOffBall(Overlay from, Snowball b, float x, float y, bool held)
        {
            int gx = (int)Math.Floor(x + from.Bounds.X), gy = (int)Math.Floor(y + from.Bounds.Y);
            foreach (var o in overlays)
            {
                if (o == from || !o.Drawing || !o.Bounds.Contains(gx, gy)) continue;
                float cx = held ? gx : b.X + from.Bounds.X, cy = held ? gy : b.Y + from.Bounds.Y;
                o.AdoptBall(b, cx - o.Bounds.X, cy - o.Bounds.Y, o.Scale / from.Scale, held);
                return true;
            }
            return false;
        }

        // Once an hour, at a random moment within that hour, Santa drops a present.
        double giftHour, giftAt = Rand.Range(0f, 3600f);
        bool giftPending;

        void GiftSchedule()
        {
            if (t >= giftAt)
            {
                giftHour += 3600;
                giftAt = giftHour + Rand.Range(0f, 3600f);
                if (s.Santa) giftPending = true;
            }
            if (!giftPending) return;
            foreach (var o in overlays)
                if (o.HasGift) { giftPending = false; return; } // an unopened one is still waiting
            // Prefer the monitor the user is looking at (the one with the cursor).
            Overlay first = null;
            foreach (var o in overlays) if (mouse.Valid && o.Bounds.Contains((int)mouse.X, (int)mouse.Y)) first = o;
            if (first != null && first.TryDropGift(s)) { giftPending = false; return; }
            foreach (var o in overlays)
                if (o != first && o.TryDropGift(s)) { giftPending = false; return; }
        }

        void OnGiftOpened(Overlay o)
        {
            PhotoViewer.ShowOn(o.Bounds);
        }

        /// <summary>Sends Santa across the monitor with the cursor.</summary>
        void CallSanta()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            foreach (var o in overlays)
                if (o.Bounds.Contains(p.X, p.Y)) o.CallSanta(s);
        }

        /// <summary>Puts a snow gun on the monitor with the cursor (or takes them all away).</summary>
        void ToggleGun()
        {
            bool on = !gunItem.Checked;
            gunItem.Checked = on;
            Native.POINT p;
            Native.GetCursorPos(out p);
            foreach (var o in overlays)
                o.SetGun(on && o.Bounds.Contains(p.X, p.Y), s, p.X);
        }

        void OnDisplayChanged(object sender, EventArgs e) { displayChanged = true; }

        /// <summary>Nobody sees the desktop while the session is locked or switched away: stop drawing.</summary>
        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect
                || e.Reason == SessionSwitchReason.RemoteDisconnect)
                locked = true;
            else if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect
                || e.Reason == SessionSwitchReason.RemoteConnect)
                locked = false;
        }

        void BuildOverlays()
        {
            foreach (var o in overlays) o.Dispose();
            overlays.Clear();
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                try { overlays.Add(new Overlay(screens[i], i, s)); }
                catch (Exception) { /* skip a monitor we cannot draw on */ }
            }
            var hs = new List<IntPtr>();
            foreach (var o in overlays) { hs.Add(o.Handle); o.BallHandOff = HandOffBall; o.GiftOpened = OnGiftOpened; }
            ledges.SetIgnored(hs);
            var mons = new Rectangle[screens.Length];
            for (int i = 0; i < screens.Length; i++) mons[i] = screens[i].Bounds;
            ledges.SetMonitors(mons);
        }

        /// <summary>Snow falling off a window: hand it to whichever monitor it is over.</summary>
        void OnShed(float gx, float gy, float r)
        {
            foreach (var o in overlays)
                if (o.Bounds.Contains((int)gx, (int)gy)) { o.AddFalling(gx, gy, r); return; }
        }

        // Signalled when Flurry is started again while running: open the settings so the user sees it.
        readonly EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);

        void OnTick(object sender, EventArgs e)
        {
            if (showEvent.WaitOne(0)) ShowSettings();
            double now = clock.Elapsed.TotalSeconds;
            // WM_TIMER rounds intervals up to the ~15.6 ms system tick, so pace frames here instead.
            if (now - last < frameTime - 0.002) return;
            float dt = (float)Math.Min(0.1, now - last);
            last = now;
            if (paused || locked) return;

            if (displayChanged) { displayChanged = false; BuildOverlays(); }
            if (decorChanged)
            {
                decorChanged = false;
                foreach (var o in overlays) o.RebuildDecor(s);
            }

            slowAcc += dt;
            if (slowAcc >= 1f) { slowAcc = 0; SlowChecks(); }

            t += dt;
            wind.Update(dt, s);
            ReadMouse(dt);

            // Every frame: where the windows are (snow ledges) and which monitors have a fullscreen app.
            ledges.BehindMaximized = s.BehindMaximized;
            ledges.Refresh();
            IntPtr fgFull = ForegroundExclusiveFullscreen();
            foreach (var o in overlays)
            {
                IntPtr fs;
                if (!ledges.Fullscreen.TryGetValue(o.Bounds, out fs)) fs = IntPtr.Zero;
                if (fs == IntPtr.Zero && fgFull != IntPtr.Zero
                    && Native.MonitorFromWindow(fgFull, Native.MONITOR_DEFAULTTONEAREST) == o.HMon
                    && Covers(fgFull, o.Bounds)) fs = fgFull;
                o.SetBehind(fs);
            }

            float ledgeMaxH = (4f + 30f * s.DriftDepth / 100f) * s.SceneSize / 100f;
            if (s.Drifts) ledges.Update(dt, t, ledgeMaxH, wind.Value);
            else ledges.Clear();
            foreach (var o in overlays) o.Tick(dt, t, wind.Value, s, mouse, reducedMotion, ledges.Active, ledgeMaxH);
            GiftSchedule();
        }

        void ReadMouse(float dt)
        {
            Native.POINT p;
            if (!Native.GetCursorPos(out p)) { mouse.Valid = false; return; }
            if (haveLastMouse && dt > 0)
            {
                float vx = (p.X - lastMx) / dt, vy = (p.Y - lastMy) / dt;
                mouse.Vx = mouse.Vx * 0.5f + vx * 0.5f;
                mouse.Vy = mouse.Vy * 0.5f + vy * 0.5f;
            }
            lastMx = p.X; lastMy = p.Y; haveLastMouse = true;
            mouse.X = p.X; mouse.Y = p.Y; mouse.Valid = true;
            mouse.Ctrl = (Native.GetAsyncKeyState(Native.VK_CONTROL) & 0x8000) != 0;
            mouse.Button = (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0;
        }

        /// <summary>Once a second: follow taskbar moves, save power on battery, stay above other topmost windows.</summary>
        void SlowChecks()
        {
            reducedMotion = !Native.AnimationsEnabled();
            MaybeCheckForUpdate();
            if (DateTime.Now >= nextPhotoSync)
            {
                nextPhotoSync = DateTime.Now.AddMinutes(5);
                PhotoSync.SyncAsync();
            }

            bool onBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
            int fps = onBattery ? Math.Min(s.Fps, 20) : s.Fps;
            frameTime = 1.0 / fps;

            var screens = Screen.AllScreens;
            foreach (var o in overlays)
                foreach (var sc in screens)
                    if (sc.Bounds == o.Bounds) o.SetWorkArea(sc.WorkingArea, s);

            foreach (var o in overlays) o.KeepOnTop();
        }

        /// <summary>
        /// Exclusive-mode D3D games and presentation mode don't always show up as a window covering
        /// the monitor, so also ask the shell. Returns the foreground window in that case.
        /// </summary>
        static IntPtr ForegroundExclusiveFullscreen()
        {
            int state;
            try
            {
                // 3 = QUNS_RUNNING_D3D_FULL_SCREEN, 4 = QUNS_PRESENTATION_MODE
                if (Native.SHQueryUserNotificationState(out state) == 0 && (state == 3 || state == 4))
                {
                    // Presentation mode can be on with nothing fullscreen at all; with every window
                    // minimised the "foreground" is the desktop itself. Only a real app counts.
                    IntPtr fg = Native.GetForegroundWindow();
                    if (fg != IntPtr.Zero && !Native.IsShell(Native.ClassOf(fg)) && !Native.IsOverlayLike(fg)) return fg;
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        static bool Covers(IntPtr h, Rectangle monitor)
        {
            Native.RECT r;
            if (!Native.GetWindowRect(h, out r)) return false;
            return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).Contains(monitor);
        }

        /// <summary>A text report of what Flurry sees, to paste into a message when something's off.</summary>
        string Diagnostics()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("Flurry " + Installer.Version + " 진단 정보 (" + DateTime.Now + ")");
            sb.AppendLine("Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " 64bit" : " 32bit")
                + ", .NET " + Environment.Version + ", 실행 위치 " + Application.ExecutablePath);
            sb.AppendLine("일시정지=" + paused + ", 잠금=" + locked + ", 프레임=" + Math.Round(1.0 / frameTime)
                + "fps, 애니메이션 줄이기=" + reducedMotion);
            sb.AppendLine("설정: 양=" + s.Amount + " 쌓임=" + s.Drifts + " 최대화창뒤로=" + s.BehindMaximized + " 장식=" + s.Scenery + "/" + s.Lights);
            int quns = -1;
            try { Native.SHQueryUserNotificationState(out quns); } catch { }
            IntPtr fg = Native.GetForegroundWindow();
            sb.AppendLine("알림 상태(QUNS)=" + quns + ", 활성 창: " + Describe(fg));
            var screens = Screen.AllScreens;
            sb.AppendLine("모니터 " + screens.Length + "개, 오버레이 " + overlays.Count + "개");
            foreach (var sc in screens)
                sb.AppendLine("  " + sc.DeviceName + (sc.Primary ? " (주)" : "") + " " + sc.Bounds + " 작업영역 " + sc.WorkingArea);
            foreach (var o in overlays)
            {
                sb.AppendLine("  오버레이 " + o.Bounds + " 배율 " + o.Scale + " 숨김=" + o.Hidden + " 그리는중=" + o.Drawing
                    + " 표시결과=" + (o.LastPresentOk ? "OK" : "실패(" + o.LastPresentError + ")"));
                if (o.BehindOf != IntPtr.Zero) sb.AppendLine("    → 이 창 뒤에 숨어 있음: " + Describe(o.BehindOf));
            }
            return sb.ToString();
        }

        static string Describe(IntPtr h)
        {
            if (h == IntPtr.Zero) return "(없음)";
            string proc = "?";
            try
            {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                proc = Process.GetProcessById((int)pid).ProcessName;
            }
            catch { }
            Native.RECT r;
            Native.GetWindowRect(h, out r);
            // No window titles: they can carry private things (chat names, documents).
            return proc + " [" + Native.ClassOf(h) + "] " + Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
                + " 최대화=" + Native.IsZoomed(h) + " exstyle=0x" + Native.GetWindowLong(h, Native.GWL_EXSTYLE).ToString("X");
        }

        void CopyDiagnostics()
        {
            string text = Diagnostics();
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Flurry-diag.txt"), text); } catch { }
            try { Clipboard.SetText(text); } catch { }
            MessageBox.Show("진단 정보를 복사했어요.\n메신저 창에 붙여 넣기(Ctrl+V)해서 보내 주세요.", "Flurry");
        }

        void TogglePause()
        {
            paused = !paused;
            pauseItem.Checked = paused;
            tray.Icon = paused ? iconPaused : iconOn;
            foreach (var o in overlays) o.SetHidden(paused);
            if (!paused) last = clock.Elapsed.TotalSeconds;
        }

        void ShowSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Activate();
                return;
            }
            settingsForm = new SettingsForm(s);
            settingsForm.Diagnose = CopyDiagnostics;
            settingsForm.FormClosed += delegate { s.Save(); settingsForm = null; };
            settingsForm.Show();
            settingsForm.Activate();
        }

        void Quit()
        {
            timer.Stop();
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            s.Save();
            foreach (var o in overlays) o.Dispose();
            overlays.Clear();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }

        static Icon MakeIcon(bool paused)
        {
            const int sz = 32;
            using (var b = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(b))
                using (var p = new Pen(paused ? Color.FromArgb(150, 150, 160) : Color.FromArgb(110, 185, 255), 2.8f))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.TranslateTransform(16, 16);
                    for (int a = 0; a < 6; a++)
                    {
                        g.DrawLine(p, 0, 0, 0, -13);
                        g.DrawLine(p, 0, -8, -4.5f, -12.5f);
                        g.DrawLine(p, 0, -8, 4.5f, -12.5f);
                        g.RotateTransform(60);
                    }
                }
                IntPtr h = b.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return icon;
            }
        }
    }
}
