using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Flurry
{
    /// <summary>Settings window. Every control applies live; the file is saved when the window closes.</summary>
    class SettingsForm : Form
    {
        readonly Settings s;
        readonly float k;
        int y;
        TabPage page;

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Flurry";

        public SettingsForm(Settings settings)
        {
            s = settings;
            using (var gg = CreateGraphics()) k = gg.DpiX / 96f;

            Text = "Flurry 설정";
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            ClientSize = new Size(S(420), S(470));

            var tabs = new TabControl();
            tabs.Location = new Point(S(10), S(10));
            tabs.Size = new Size(S(400), S(410));
            Controls.Add(tabs);

            Begin(tabs, "눈");
            Slider("눈의 양", 0, 100, s.Amount, delegate(int v) { s.Amount = v; });
            Slider("떨어지는 속도", 0, 100, s.Speed, delegate(int v) { s.Speed = v; });
            Slider("눈송이 크기", 0, 100, s.Size, delegate(int v) { s.Size = v; });
            Slider("바람 (← 50 →)", 0, 100, s.Wind, delegate(int v) { s.Wind = v; });
            Slider("돌풍", 0, 100, s.Gusts, delegate(int v) { s.Gusts = v; });
            Slider("쌓이는 깊이", 0, 100, s.DriftDepth, delegate(int v) { s.DriftDepth = v; });
            Check("작업 표시줄 위에 눈 쌓기", s.Drifts, delegate(bool v) { s.Drifts = v; });
            Check("마우스로 눈 쓸기·굴리기 / 전구·산타 건드리기", s.Interact, delegate(bool v) { s.Interact = v; });

            Begin(tabs, "장식");
            Check("전구 달기", s.Lights, delegate(bool v) { s.Lights = v; });
            Combo("전구 모양", new[] { "C9 큰 전구", "미니 전구", "둥근 전구" }, s.LightStyle, delegate(int v) { s.LightStyle = v; });
            Combo("애니메이션", new[] { "계속 켜짐", "반짝임", "따라가기", "물결", "서서히 바뀜" }, s.LightAnim, delegate(int v) { s.LightAnim = v; });
            Combo("색상", new[] { "클래식 컬러", "따뜻한 흰색", "얼음", "빨강 / 초록" }, s.Palette, delegate(int v) { s.Palette = v; });
            Check("트리와 눈사람", s.Scenery, delegate(bool v) { s.Scenery = v; });
            Check("루돌프 썰매를 탄 산타 (가끔 선물을 떨어뜨려요)", s.Santa, delegate(bool v) { s.Santa = v; });
            Slider("장식 크기 (%)", 100, 300, s.SceneSize, delegate(int v) { s.SceneSize = v; });
            Check("눈이 많이 쌓이면 제설차가 치우기", s.AutoPlow, delegate(bool v) { s.AutoPlow = v; });
            Slider("인공 제설기 세기", 0, 100, s.GunPower, delegate(int v) { s.GunPower = v; });

            Begin(tabs, "일반");
            Combo("프레임", new[] { "30 fps (가볍게)", "60 fps (부드럽게)" }, s.Fps >= 60 ? 1 : 0, delegate(int v) { s.Fps = v == 1 ? 60 : 30; });
            Check("최대화된 창이 있으면 그 창 뒤로 숨기", s.BehindMaximized, delegate(bool v) { s.BehindMaximized = v; });
            Check("Windows 시작 시 실행", GetStartup(), SetStartup);
            Check("새 버전이 나오면 알려 주기", s.AutoUpdate, delegate(bool v) { s.AutoUpdate = v; });
            var note = new Label();
            note.Text = "배터리를 쓸 때는 20fps로 줄여요. 전체 화면 앱이나 게임(그리고 위 옵션을 켜면 최대화된 창)이 있는 모니터에서는 그 창 뒤로 내려가요.";
            note.Location = new Point(S(14), y + S(8));
            note.Size = new Size(S(360), S(60));
            note.ForeColor = SystemColors.GrayText;
            page.Controls.Add(note);

            var diag = new Button();
            diag.Text = "진단 정보 복사";
            diag.Size = new Size(S(120), S(30));
            diag.Location = new Point(S(12), ClientSize.Height - S(30) - S(10));
            diag.Click += delegate { if (Diagnose != null) Diagnose(); };
            Controls.Add(diag);

            var close = new Button();
            close.Text = "닫기";
            close.Size = new Size(S(90), S(30));
            close.Location = new Point(ClientSize.Width - close.Width - S(12), ClientSize.Height - close.Height - S(10));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            AcceptButton = close;
            CancelButton = close;
        }

        /// <summary>Copies a diagnostics report (set by the app).</summary>
        public Action Diagnose;

        int S(int v) { return (int)Math.Round(v * k); }

        void Begin(TabControl tabs, string title)
        {
            page = new TabPage(title);
            page.UseVisualStyleBackColor = true;
            tabs.TabPages.Add(page);
            y = S(12);
        }

        void Slider(string label, int min, int max, int value, Action<int> set)
        {
            var l = new Label();
            l.Text = label;
            l.Location = new Point(S(14), y + S(4));
            l.Size = new Size(S(120), S(22));
            var val = new Label();
            val.Text = value.ToString();
            val.Location = new Point(S(336), y + S(4));
            val.Size = new Size(S(44), S(22));
            var tb = new TrackBar();
            tb.Minimum = min; tb.Maximum = max;
            tb.Value = Math.Max(min, Math.Min(max, value));
            tb.TickStyle = TickStyle.None;
            tb.SmallChange = 1;
            tb.LargeChange = (max - min) / 10;
            tb.Location = new Point(S(130), y);
            tb.Size = new Size(S(200), S(30));
            tb.ValueChanged += delegate
            {
                val.Text = tb.Value.ToString();
                set(tb.Value);
                s.RaiseChanged();
            };
            page.Controls.Add(l); page.Controls.Add(tb); page.Controls.Add(val);
            y += S(36);
        }

        void Check(string label, bool value, Action<bool> set)
        {
            var cb = new CheckBox();
            cb.Text = label;
            cb.Checked = value;
            cb.Location = new Point(S(14), y + S(4));
            cb.Size = new Size(S(360), S(24));
            cb.CheckedChanged += delegate { set(cb.Checked); s.RaiseChanged(); };
            page.Controls.Add(cb);
            y += S(32);
        }

        void Combo(string label, string[] items, int index, Action<int> set)
        {
            var l = new Label();
            l.Text = label;
            l.Location = new Point(S(14), y + S(6));
            l.Size = new Size(S(110), S(22));
            var cb = new ComboBox();
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.Items.AddRange(items);
            cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, index));
            cb.Location = new Point(S(130), y + S(2));
            cb.Size = new Size(S(200), S(24));
            cb.SelectedIndexChanged += delegate { set(cb.SelectedIndex); s.RaiseChanged(); };
            page.Controls.Add(l); page.Controls.Add(cb);
            y += S(36);
        }

        static bool GetStartup()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && key.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        static void SetStartup(bool on)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null) return;
                    if (on) key.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else key.DeleteValue(RunName, false);
                }
            }
            catch { }
        }
    }
}
