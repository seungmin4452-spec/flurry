using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Flurry")]
[assembly: AssemblyDescription("바탕화면에 눈이 내려요")]
[assembly: AssemblyProduct("Flurry")]
[assembly: AssemblyVersion(Flurry.Installer.Version + ".0")]
[assembly: AssemblyFileVersion(Flurry.Installer.Version + ".0")]

namespace Flurry
{
    /// <summary>
    /// Flurry.exe is its own installer (a separate setup.exe carrying the app inside gets flagged by
    /// some antivirus heuristics). Run from anywhere but the install folder, it offers to install
    /// itself per user (no admin):
    ///   FlurrySetup.exe            installer window (install / just run / cancel)
    ///   FlurrySetup.exe /S         silent install with the default options
    ///   Flurry.exe /run            run without installing
    ///   Flurry.exe /uninstall [/S] remove (the "Installed apps" entry calls this)
    ///   Flurry-update.exe /update  install over the current one, keeping its options (used by Updater)
    /// </summary>
    static class Installer
    {
        public const string Version = "1.3.1";
        const string AppName = "Flurry";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Flurry";

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Flurry"); } }
        public static string Exe { get { return Path.Combine(Dir, "Flurry.exe"); } }
        static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Flurry.lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Flurry.lnk"); } }
        static string Self { get { return Path.GetFullPath(Application.ExecutablePath); } }

        static bool InInstallDir()
        {
            return string.Equals(Path.GetDirectoryName(Self).TrimEnd('\\'), Path.GetFullPath(Dir).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }

        public static bool Installed { get { return File.Exists(Exe); } }

        /// <summary>Handles install/uninstall. Returns true if the app should not start.</summary>
        public static bool Handle(string[] args)
        {
            bool silent = false, uninstall = false, run = false, update = false;
            foreach (var a in args)
            {
                string x = a.ToLowerInvariant();
                if (x == "/s" || x == "/silent" || x == "-s") silent = true;
                else if (x == "/uninstall" || x == "-uninstall") uninstall = true;
                else if (x == "/run" || x == "/portable") run = true;
                else if (x == "/update") { update = true; silent = true; }
            }
            try
            {
                if (uninstall)
                {
                    if (InInstallDir())
                    {
                        // A program can't delete the folder it runs from: hand over to a copy in %TEMP%.
                        string tmp = Path.Combine(Path.GetTempPath(), "FlurryUninstall.exe");
                        File.Copy(Self, tmp, true);
                        Process.Start(new ProcessStartInfo(tmp, string.Join(" ", args)) { UseShellExecute = false });
                    }
                    else Uninstall(silent);
                    return true;
                }
                if (update)
                {
                    bool startup;
                    using (var r = Registry.CurrentUser.OpenSubKey(RunKey))
                        startup = r != null && r.GetValue(AppName) != null;
                    Install(File.Exists(DesktopLink), startup, true);
                    return true;
                }
                if (run || InInstallDir()) return false;
                if (silent) { Install(false, true, true); return true; }

                var form = new SetupForm();
                Application.Run(form);
                return !form.RunWithoutInstalling;
            }
            catch (Exception e)
            {
                if (!silent) MessageBox.Show("문제가 생겨서 끝내지 못했어요.\n\n" + e.Message, "Flurry", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "FlurrySetup.log"), DateTime.Now + " " + e + Environment.NewLine); } catch { }
                return true;
            }
        }

        /// <summary>Stops any other running Flurry (an older install), never this process.</summary>
        static void StopOthers()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcessesByName(AppName))
            {
                if (p.Id == me) continue;
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
        }

        public static void Install(bool desktopShortcut, bool startup, bool launch)
        {
            StopOthers();
            Directory.CreateDirectory(Dir);
            File.Copy(Self, Exe, true);

            Shortcut(StartMenuLink, Exe);
            if (desktopShortcut) Shortcut(DesktopLink, Exe);
            else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);

            using (var r = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (startup) r.SetValue(AppName, "\"" + Exe + "\"");
                else r.DeleteValue(AppName, false);
            }

            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Flurry");
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Flurry");
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + Exe + "\" /uninstall");
                k.SetValue("QuietUninstallString", "\"" + Exe + "\" /uninstall /S");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
            }

            if (launch) Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Dir, UseShellExecute = true });
        }

        static void Uninstall(bool silent)
        {
            if (!silent && MessageBox.Show("Flurry를 제거할까요?", "Flurry 제거", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            StopOthers();
            using (var r = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (r != null) r.DeleteValue(AppName, false);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            foreach (var l in new[] { StartMenuLink, DesktopLink })
                if (File.Exists(l)) File.Delete(l);
            for (int i = 0; i < 10 && Directory.Exists(Dir); i++)
            {
                try { Directory.Delete(Dir, true); }
                catch (IOException) { System.Threading.Thread.Sleep(300); }               // the app may still be exiting
                catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(300); }
            }

            // Downloaded present photos are only a cache (%LOCALAPPDATA%\Flurry).
            try { Directory.Delete(Path.GetDirectoryName(PhotoSync.Dir), true); } catch { }

            if (!silent)
            {
                string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Flurry");
                if (Directory.Exists(settings) && MessageBox.Show("설정 파일도 지울까요?\n(다시 설치할 때 지금 설정을 쓰려면 [아니요])",
                        "Flurry 제거", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Directory.Delete(settings, true);
                MessageBox.Show("Flurry를 제거했어요.", "Flurry 제거", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        /// <summary>Creates a .lnk through the Windows Script Host shell object.</summary>
        static void Shortcut(string path, string target)
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            var lt = lnk.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "바탕화면에 눈이 내려요" });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }
    }

    class SetupForm : Form
    {
        readonly float k;
        readonly CheckBox desktop, startup, launch;
        public bool RunWithoutInstalling;

        int S(float v) { return (int)Math.Round(v * k); }

        public SetupForm()
        {
            using (var g = CreateGraphics()) k = g.DpiX / 96f;
            Text = "Flurry 설치";
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(460), S(300));
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var title = new Label();
            title.Text = "Flurry";
            title.Font = new Font("Segoe UI Semibold", 18f);
            title.Location = new Point(S(24), S(18));
            title.AutoSize = true;
            Controls.Add(title);

            AddLabel("바탕화면에 눈이 내리고, 작업 표시줄과 창 위에 쌓여요.  버전 " + Installer.Version, 62);
            AddLabel("설치 위치: %LOCALAPPDATA%\\Programs\\Flurry  (관리자 권한 필요 없음)", 84);

            desktop = Check("바탕화면에 바로가기 만들기", 120, true);
            startup = Check("Windows 시작 시 자동으로 실행", 148, true);
            launch = Check("설치가 끝나면 바로 실행", 176, true);

            var install = AddButton(Installer.Installed ? "업데이트" : "설치", 0);
            install.Click += delegate { DoInstall(install); };
            AcceptButton = install;

            var justRun = AddButton("설치 없이 실행", 1);
            justRun.Click += delegate { RunWithoutInstalling = true; Close(); };

            var cancel = AddButton("취소", 2);
            cancel.Click += delegate { Close(); };
            CancelButton = cancel;
        }

        void AddLabel(string text, int y)
        {
            var l = new Label();
            l.Text = text;
            l.ForeColor = Color.FromArgb(90, 90, 100);
            l.Location = new Point(S(26), S(y));
            l.Size = new Size(S(420), S(20));
            Controls.Add(l);
        }

        Button AddButton(string text, int slot)
        {
            var b = new Button();
            b.Text = text;
            b.Size = new Size(S(116), S(32));
            // Slots 0 (install) and 2 (cancel) sit together on the right; slot 1 (just run) on the left.
            int x = slot == 1 ? S(24) : ClientSize.Width - S(24) - b.Width - (slot == 0 ? b.Width + S(8) : 0);
            b.Location = new Point(x, ClientSize.Height - S(50));
            Controls.Add(b);
            return b;
        }

        CheckBox Check(string text, int y, bool on)
        {
            var c = new CheckBox();
            c.Text = text;
            c.Checked = on;
            c.Location = new Point(S(26), S(y));
            c.Size = new Size(S(400), S(24));
            Controls.Add(c);
            return c;
        }

        void DoInstall(Button b)
        {
            b.Enabled = false;
            Cursor = Cursors.WaitCursor;
            try
            {
                Installer.Install(desktop.Checked, startup.Checked, launch.Checked);
                Cursor = Cursors.Default;
                MessageBox.Show(this, "설치가 끝났어요.\n\n" +
                    "• 화면 오른쪽 아래 알림 영역의 눈송이 아이콘: 왼쪽 클릭은 설정, 오른쪽 클릭은 메뉴예요.\n" +
                    "• 쌓인 눈을 Ctrl + 클릭하면 눈덩이를 만들 수 있어요. 끌면 굴러가고, 놓으면 던져져요.\n" +
                    "• 제거는 Windows 설정 → 앱 → 설치된 앱에서 할 수 있어요.",
                    "Flurry 설치", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception e)
            {
                Cursor = Cursors.Default;
                b.Enabled = true;
                MessageBox.Show(this, "설치하지 못했어요.\n\n" + e.Message, "Flurry 설치", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
