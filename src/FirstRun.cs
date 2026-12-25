// 처음 실행 설정 마법사: ① 모양 → ② 시작 · 업데이트 → ③ 정리 방식 → ④ 제외할 폴더 → ⑤ 실험실 → ⑥ 준비 완료
// · 설정에 firstrun.done 이 없을 때 한 번만 뜸 (열자마자 '본 것' 으로 저장 → 중간에 닫아도 다시 안 뜸)
// · 업데이트로 이 버전을 처음 켠 기존 사용자(설정 파일이 이미 있음)에게는 뜨지 않음
// · 단계마다 고른 값은 '다음' 을 누를 때 적용, '건너뛰기' 는 그 단계를 바꾸지 않고 넘어감. 아무것도 안 고르면 아무 값도 쓰지 않음
// · 설정 › 처음 설정 › '처음 설정 다시' 로 언제든 다시 열 수 있음
// · 키보드: Tab · ↑↓ 이동, Space 켜기/끄기, Enter 다음, PageUp · Alt+← 이전, Esc 닫기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace StoraNow
{
    static class FirstRun
    {
        public static bool Due => !DevShot.On && !Kit.GetBool("firstrun.done", false);
        static string SetPath => Path.Combine(Kit.DataDir, "settings.json");

        /// <summary>기존 사용자(설정 파일이 이미 있음)는 업데이트 뒤에 마법사를 보지 않게 완료 표시만 해 둠</summary>
        public static void MarkExistingUser()
        {
            if (Kit.GetRaw("firstrun.done") != null) return;
            if (File.Exists(SetPath)) Kit.Set("firstrun.done", true);
        }

        /// <summary>마법사 열기 (모달). 테마 · 언어를 바꾸면 새 모양으로 다음 단계부터 다시 열고, 끝나면 본 창을 다시 그림</summary>
        public static void Run(KitForm owner)
        {
            if (Kit.GetRaw("firstrun.done") == null && Kit.GetRaw("delete.how") == null) MainForm.How = "box";   // 새로 쓰는 사람은 되돌림 상자부터 (예전부터 쓰던 사람의 방법은 그대로)
            Kit.Set("firstrun.done", true);   // 중간에 닫아도 '본 것'
            int step = 0; bool look = false;
            while (true)
            {
                using (var w = new Wizard(step))
                {
                    if (owner != null && !owner.IsDisposed) w.ShowDialog(owner); else w.ShowDialog();
                    if (w.RestartAt < 0) break;
                    step = w.RestartAt; look = true;
                }
            }
            MainForm.ApplyJunkSel();
            if (owner == null || owner.IsDisposed) return;
            if (look) Kit.RequestRebuild(); else owner.RefreshPage();
        }

        // ── 개발 · 검수용: 화면 밖에 띄워 단계마다 PNG (사용자 화면에 창이 보이지 않음) ──
        public static void Shots(string dir, bool en)
        {
            DevShot.On = true;
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string keep = Kit.Get("theme", "auto");
            I18n.Init(en ? "en" : "ko");
            string sfx = en ? "-en" : "";
            try
            {
                foreach (var th in new[] { "light", "dark", "claude-light" })
                {
                    Kit.Set("theme", th); Kit.ApplyTheme();
                    for (int i = 0; i < Wizard.Steps.Length; i++)
                        using (var w = Offscreen(new Wizard(i)))
                        {
                            w.Show(); Pump(500);
                            Save(w, Path.Combine(dir, $"firstrun-{i + 1}-{th}{sfx}.png"));
                            if (w.ScrollEnd()) { Pump(200); Save(w, Path.Combine(dir, $"firstrun-{i + 1}b-{th}{sfx}.png")); }
                            w.Close();
                        }
                    MainForm.DemoData();
                    var f = Offscreen(new MainForm());
                    f.Show(); Pump(400); f.ShowPage("settings"); Pump(400);
                    Save(f, Path.Combine(dir, $"settings-{th}{sfx}.png"));
                    f.MarkRebuilding(); f.Close(); f.Dispose(); Pump(100);
                }
            }
            finally { Kit.Set("theme", keep); }
        }

        static T Offscreen<T>(T f) where T : Form
        {
            f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-32000, -32000); f.ShowInTaskbar = false;
            if (f is Wizard w) w.NoActivate = true;
            return f;
        }
        static void Save(Form f, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                bmp.Save(path, ImageFormat.Png);
            }
        }
        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); System.Threading.Thread.Sleep(15); } }

        // ── 개발 · 검수용 자체 시험: 포터블 사본(빈 data)에서 실행. 결과를 <dir>\firstrun-test.txt 로 ──
        public static int SelfTest(string dir)
        {
            DevShot.On = true;
            Directory.CreateDirectory(dir);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            I18n.Init("ko"); Kit.ApplyTheme();
            var log = new StringBuilder(); int fail = 0;
            void Check(string name, bool ok) { log.AppendLine((ok ? "PASS  " : "FAIL  ") + name); if (!ok) fail++; }
            string Keys_() => string.Join(",", ReadKeys().OrderBy(x => x));
            if (!Kit.Portable || File.Exists(SetPath)) { File.WriteAllText(Path.Combine(dir, "firstrun-test.txt"), "포터블 사본 · 빈 data 에서만 실행하세요."); return 2; }

            DevShot.On = false;
            Check("처음 실행이면 마법사를 띄움 (Due)", Due);
            MarkExistingUser();
            Check("설정 파일이 없으면 기존 사용자로 보지 않음", Due && !File.Exists(SetPath));
            DevShot.On = true;
            Kit.Set("firstrun.done", true);

            // 1) 아무것도 안 고르고 끝까지 '다음' → firstrun.done 말고는 아무 값도 안 씀
            using (var w = Offscreen(new Wizard(0)))
            {
                w.Show(); Pump(200);
                for (int i = 0; i < Wizard.Steps.Length; i++) { w.Key(Keys.Enter); Pump(80); }
                Check("기본값 그대로 끝까지 → 쓴 값 없음 (" + Keys_() + ")", Keys_() == "firstrun.done");
                Check("마지막 단계에서 Enter → 닫힘", w.IsDisposed || !w.Visible);
            }
            // 2) 건너뛰기: ② 단계에서 자동 확인을 끄고 '건너뛰기' → 안 씀
            using (var w = Offscreen(new Wizard(1)))
            {
                w.Show(); Pump(200);
                w.Key(Keys.Tab); w.Key(Keys.Space);   // 첫 항목 = 자동으로 확인 → 끔
                w.SkipStep(); Pump(80);
                Check("건너뛰기는 그 단계 값을 쓰지 않음", Kit.GetRaw("update.auto") == null && w.Step == 2);
                // 3) ③ 정리 방식: 휴지통 끄기 (키보드) → 다음 → 씀
                w.Key(Keys.Tab); w.TestNextChoice(); w.Key(Keys.Control | Keys.Enter); Pump(80);
                Check("키보드로 지우는 방법 바꾸기 → delete.how=direct", Kit.Get("delete.how", "") == "direct");
                Check("정크 기본 항목은 안 건드리면 안 씀", Kit.GetRaw("junk.sel") == null);
                // 4) ④ 제외할 폴더: 하나 더하고 다음
                w.TestAddExclusion(dir); w.Key(Keys.Enter); Pump(80);
                Check("제외할 폴더 저장", Finder.Exclusions.Any(x => x.Equals(dir, StringComparison.OrdinalIgnoreCase)));
                // 5) ⑤ 실험실: 위험하지 않은 '열 때 정크 미리 검사' 켜고 다음
                w.TestSetLab("autoscan", true); w.Key(Keys.Enter); Pump(80);
                Check("실험 기능 켜기 → lab.autoscan=true", Labs.On("autoscan"));
                Check("다른 실험 기능은 그대로 꺼짐", !Labs.On("travel") && !Labs.On("compress") && Labs.SysLabs.All(x => !Labs.On(x.Id)));
                Check("⑥ 요약 단계", w.Step == 5);
                w.Key(Keys.Escape); Pump(80);
            }
            // 6) ① 모양: 다크로 바꾸고 다음 → 다시 열 단계 = 2
            using (var w = Offscreen(new Wizard(0)))
            {
                w.Show(); Pump(200);
                w.Key(Keys.Tab); w.Key(Keys.Down); w.Key(Keys.Space);   // 자동 → 심플 다크
                w.Key(Keys.Enter); Pump(80);
                Check("테마 바꾸고 다음 → theme=dark, 새 모양으로 ② 단계부터 다시 열기", Kit.Get("theme", "") == "dark" && w.RestartAt == 1);
            }
            // 7) 기존 사용자: 설정 파일이 있고 완료 표시가 없으면 완료로 표시
            Kit.Set("firstrun.done", null);
            DevShot.On = false;
            MarkExistingUser();
            Check("업데이트한 기존 사용자에게는 안 뜸", !Due);
            DevShot.On = true;

            File.WriteAllText(Path.Combine(dir, "firstrun-test.txt"), log.ToString() + (fail == 0 ? "ALL PASS" : fail + " FAIL") + Environment.NewLine, new UTF8Encoding(false));
            return fail == 0 ? 0 : 1;
        }
        static IEnumerable<string> ReadKeys()
        {
            try { return MiniJson.Obj(MiniJson.Parse(File.ReadAllText(SetPath, Encoding.UTF8))).Keys.ToList(); } catch { return new string[0]; }
        }
    }

    sealed class Wizard : ThemedForm
    {
        public static readonly string[] Steps = { "모양", "시작 · 업데이트", "정리 방식", "제외할 폴더", "실험실", "준비 완료" };
        static readonly int[] DayOpts = { 90, 180, 365, 730, 1095 };
        static readonly string[] DayLabels = { "3개월 넘게", "6개월 넘게", "1년 넘게", "2년 넘게", "3년 넘게" };
        static readonly string[] Themes = { "auto", "dark", "light", "dark-plus", "light-plus", "claude-dark", "claude-light" };
        static readonly string[] Langs = { "auto", "ko", "en" };

        int _step;
        /// <summary>테마 · 언어를 바꿔서 새 모양으로 다시 열 단계 (-1 = 아니오)</summary>
        public int RestartAt = -1;
        public int Step => _step;
        public bool NoActivate;
        protected override bool ShowWithoutActivation => NoActivate;

        readonly FlowLayoutPanel _body;
        readonly Label _stepNo, _title;
        readonly TProgress _bar;
        readonly TButton _all, _skip, _back, _next;
        readonly List<Control> _keys = new List<Control>();
        int _ki = -1;

        // 고르는 중인 값 (단계마다 지금 설정에서 읽고, '다음' 에서 바뀐 것만 씀)
        string _theme, _lang;
        bool _upAuto, _upInst, _access; int _how;
        int _days, _keep;
        HashSet<string> _junkOn;
        List<string> _excl;
        readonly Dictionary<string, bool> _labs = new Dictionary<string, bool>();

        public Wizard(int step)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur;
            Text = I18n.T("SpaceUp 처음 설정");
            ShowMinMax = false; MinimizeBox = MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(T.Dpi(740), wa.Width - 40), Math.Min(T.Dpi(640), wa.Height - 40));
            MinimumSize = new Size(Math.Min(T.Dpi(600), wa.Width - 40), Math.Min(T.Dpi(480), wa.Height - 40));

            var head = new Panel { Dock = DockStyle.Top, Height = T.Fh(96), BackColor = t.Window };
            _stepNo = new Label { AutoSize = true, Font = t.Small, ForeColor = t.SubText, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Dpi(10)) };
            _title = new Label { AutoSize = true, Font = t.Header, ForeColor = t.Text, BackColor = Color.Transparent, Location = new Point(T.Dpi(28), T.Dpi(30)) };
            var hint = new Label { AutoSize = true, Font = t.Small, ForeColor = t.SubText, BackColor = Color.Transparent, Text = "Tab · ↑↓ 이동   Space 켜기/끄기   Enter 다음   Esc 닫기" };
            _bar = new TProgress(100);
            head.Controls.AddRange(new Control[] { _stepNo, _title, hint, _bar });
            head.Resize += (o, e) =>
            {
                _bar.Location = new Point(T.Dpi(28), head.Height - T.Dpi(14));
                _bar.Width = Math.Max(10, head.Width - T.Dpi(56));
                hint.Location = new Point(head.Width - T.Dpi(28) - hint.Width, T.Dpi(10));
            };

            var foot = new Panel { Dock = DockStyle.Bottom, Height = Math.Max(T.Fh(62), T.Ch(32) + T.Dpi(30)), BackColor = Kit.Mix(t.Window, TCard.CardFill, 0.6) };
            _all = new TButton("모두 건너뛰기", BtnKind.Ghost);
            _skip = new TButton("건너뛰기", BtnKind.Normal);
            _back = new TButton("이전", BtnKind.Normal);
            _next = new TButton("다음", BtnKind.Primary);
            foot.Controls.AddRange(new Control[] { _all, _skip, _back, _next });
            foot.Resize += (o, e) => LayoutFoot(foot);
            _all.Click += (o, e) => Close();
            _skip.Click += (o, e) => SkipStep();
            _back.Click += (o, e) => Go(_step - 1);
            _next.Click += (o, e) => Next();

            _body = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
                Padding = new Padding(T.Dpi(28), T.Dpi(8), T.Dpi(20), T.Dpi(10)), BackColor = t.Window,
            };
            Controls.Add(_body); Controls.Add(foot); Controls.Add(head);

            _step = Math.Max(0, Math.Min(Steps.Length - 1, step));
            for (int i = 0; i < Steps.Length; i++) LoadStep(i);
            Build();
            LayoutFoot(foot);
        }

        int BodyW => ClientSize.Width - T.Dpi(28 + 20) - SystemInformation.VerticalScrollBarWidth - T.Dpi(4);

        void LayoutFoot(Panel foot)
        {
            int pad = T.Dpi(28), gap = T.Dpi(8);
            int y = (foot.Height - _next.Height) / 2;
            _next.Location = new Point(foot.Width - pad - _next.Width, y);
            _back.Location = new Point(_next.Left - gap - _back.Width, y);
            _skip.Location = new Point((_step > 0 ? _back.Left : _next.Left) - gap - _skip.Width, y);
            _all.Location = new Point(pad, y);
        }

        // ═════════════ 이동 ═════════════
        void Go(int step)
        {
            if (step < 0 || step >= Steps.Length) return;
            _step = step;
            Build();
        }

        void Next()
        {
            bool restart = Commit(_step);
            if (restart) { RestartAt = Math.Min(Steps.Length - 1, _step + 1); Close(); return; }
            if (_step == Steps.Length - 1) { Close(); return; }
            LoadStep(_step);   // 쓴 값으로 다시 맞춤 (실패한 실험 기능 등)
            Go(_step + 1);
        }

        /// <summary>이 단계에서 고른 것을 버리고 다음 단계로</summary>
        internal void SkipStep()
        {
            if (_step >= Steps.Length - 1) return;
            LoadStep(_step);
            Go(_step + 1);
        }

        // ═════════════ 값 읽기 · 쓰기 ═════════════
        static int DaysNow => (int)Math.Max(0, Math.Min(DayOpts.Length - 1, Kit.GetNum("unused.days", 2)));
        static int KeepNow => (int)Math.Max(0, Math.Min(3, Kit.GetNum("dupes.keep", 0)));
        static HashSet<string> JunkNow()
        {
            var sel = Kit.Get("junk.sel", null);
            return sel != null ? new HashSet<string>(sel.Split(',').Where(x => x.Length > 0)) : new HashSet<string>(Junk.All().Where(c => c.Default).Select(c => c.Id));
        }

        void LoadStep(int step)
        {
            switch (step)
            {
                case 0: _theme = Kit.Get("theme", "auto"); _lang = Kit.Get("lang", "auto"); break;
                case 1: _upAuto = Updater.AutoCheck; _upInst = Updater.AutoInstall; break;
                case 2: _how = Array.IndexOf(MainForm.Hows, MainForm.How); _access = Kit.GetBool("unused.access", false); _days = DaysNow; _keep = KeepNow; _junkOn = JunkNow(); break;
                case 3: _excl = Finder.Exclusions.ToList(); break;
                case 4:
                    _labs.Clear();
                    foreach (var x in MainForm.LabItems) _labs[x.id] = Labs.On(x.id);
                    foreach (var x in Labs.SysLabs) _labs[x.Id] = Labs.On(x.Id);
                    break;
            }
        }

        /// <summary>바뀐 값만 씀. true = 테마 · 언어가 바뀌어 새 모양으로 다시 열어야 함</summary>
        bool Commit(int step)
        {
            switch (step)
            {
                case 0:
                    bool ch = false;
                    if (_theme != Kit.Get("theme", "auto")) { Kit.Set("theme", _theme); ch = true; }
                    if (_lang != Kit.Get("lang", "auto")) { Kit.Set("lang", _lang); ch = true; }
                    if (ch) { I18n.Init(Kit.Get("lang", "auto")); Kit.ApplyTheme(); }
                    return ch;
                case 1:
                    if (_upAuto != Updater.AutoCheck) Kit.Set("update.auto", _upAuto);
                    if (_upInst != Updater.AutoInstall) Kit.Set("update.install", _upInst);
                    break;
                case 2:
                    if (MainForm.Hows[_how] != MainForm.How) MainForm.How = MainForm.Hows[_how];
                    if (_access != Kit.GetBool("unused.access", false)) Kit.Set("unused.access", _access);
                    if (_days != DaysNow) Kit.Set("unused.days", _days);
                    if (_keep != KeepNow) Kit.Set("dupes.keep", _keep);
                    if (!_junkOn.SetEquals(JunkNow())) Kit.Set("junk.sel", string.Join(",", Junk.All().Where(c => _junkOn.Contains(c.Id)).Select(c => c.Id)));
                    break;
                case 3:
                    if (!_excl.SequenceEqual(Finder.Exclusions, StringComparer.OrdinalIgnoreCase)) Finder.SetExclusions(_excl);
                    break;
                case 4:
                    foreach (var x in MainForm.LabItems)
                        if (_labs[x.id] != Labs.On(x.id)) Kit.Set("lab." + x.id, _labs[x.id]);
                    bool reboot = false;
                    foreach (var x in Labs.SysLabs)
                    {
                        bool want = _labs[x.Id];
                        if (want == Labs.On(x.Id)) continue;
                        bool ok = want ? MainForm.SysLabApply(this, x, true) : MainForm.SysLabOff(this, x, true);
                        if (ok && x.Reboot) reboot = true;
                    }
                    if (reboot) Dialogs.Info(this, "일부 실험 기능은 Windows 를 다시 시작해야 적용됩니다.");
                    break;
            }
            return false;
        }

        // ═════════════ 그리기 ═════════════
        void Build()
        {
            var t = T.Cur;
            _body.SuspendLayout();
            foreach (Control c in _body.Controls.Cast<Control>().ToArray()) c.Dispose();
            _body.Controls.Clear();
            _keys.Clear(); _ki = -1;
            _stepNo.Text = I18n.F("{0} / {1} 단계", _step + 1, Steps.Length);
            _title.Text = I18n.T(Steps[_step]);
            _bar.Value = (_step + 1) / (double)Steps.Length;
            bool last = _step == Steps.Length - 1;
            _back.Visible = _step > 0;
            _skip.Visible = _all.Visible = !last;
            _next.Text = last ? "시작하기" : "다음";
            _next.Fit();
            switch (_step)
            {
                case 0: BuildLook(); break;
                case 1: BuildStart(); break;
                case 2: BuildClean(); break;
                case 3: BuildExclude(); break;
                case 4: BuildLabs(); break;
                default: BuildDone(); break;
            }
            _body.ResumeLayout(true);
            if (_next.Parent is Panel foot) LayoutFoot(foot);
            _body.AutoScrollPosition = Point.Empty;
        }

        Label Para(string s, bool sub = false, Color? color = null)
        {
            var l = L.Text(I18n.T(s), sub, 2000);
            if (color != null) l.ForeColor = color.Value;
            l.MaximumSize = new Size(BodyW, 0);
            l.Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(10));
            _body.Controls.Add(l);
            return l;
        }
        TCard Card(string title, string sub = null)
        {
            var c = new TCard(title, sub);
            c.SetWidth(BodyW);
            _body.Controls.Add(c);
            return c;
        }
        Label Sub(string s) { var l = KitForm.Sub(I18n.T(s)); l.MaximumSize = new Size(BodyW - T.Dpi(40), 0); return l; }
        TCheck Check(TCard c, string text, bool on, Action<bool> set, string desc = null, bool radio = false, string group = "g")
        {
            var cb = new TCheck(text, radio, group) { Checked = on };
            cb.CheckedChanged += (o, e) => set(cb.Checked);
            KitForm.Full(c, cb);
            if (desc != null) KitForm.Full(c, Sub(desc));
            _keys.Add(cb);
            return cb;
        }
        TCombo Combo(TCard c, string label, int sel, Action<int> set, params string[] items)
        {
            var cb = new TCombo(T.Dpi(300), items.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = sel };
            cb.SelectedIndexChanged += (o, e) => { if (cb.SelectedIndex >= 0) set(cb.SelectedIndex); };
            KitForm.Row(c, label, cb);
            _keys.Add(cb);
            return cb;
        }

        // ① 모양
        void BuildLook()
        {
            Para("SpaceUp 을 처음 켜셨네요. 몇 가지만 고르면 바로 쓸 수 있습니다. 모든 단계는 건너뛸 수 있고, 아무것도 고르지 않으면 지금 기본값 그대로입니다.");
            var th = Card("테마", "기본은 '자동' — Windows 의 밝은/어두운 모드를 따라갑니다");
            for (int i = 0; i < Themes.Length; i++) { string k = Themes[i]; Check(th, Kit.ThemeLabel(k), _theme == k, on => { if (on) _theme = k; }, null, true, "theme"); }
            var lg = Card("언어", "English is available too");
            string[] ll = { "자동 (Windows 언어)", "한국어", "English" };
            for (int i = 0; i < Langs.Length; i++) { string k = Langs[i]; Check(lg, ll[i], _lang == k, on => { if (on) _lang = k; }, null, true, "lang"); }
        }

        // ② 시작 · 업데이트
        void BuildStart()
        {
            var st = Card("시작");
            KitForm.Full(st, Sub("SpaceUp 은 필요할 때 여는 정리 도구라 Windows 와 함께 켜지거나 트레이에 남지 않습니다. 디스크 · 시스템 파일을 다루므로 켤 때마다 관리자 권한(UAC)을 묻습니다."));
            KitForm.Full(st, Sub("명령 줄에서도 쓸 수 있습니다: spaceup help"));
            var up = Card("업데이트", "GitHub 릴리스에서 새 버전을 확인합니다");
            Check(up, "자동으로 확인 (하루 한 번)", _upAuto, v => _upAuto = v);
            Check(up, "받아 둔 새 버전을 창을 닫을 때 자동 설치", _upInst, v => _upInst = v);
        }

        // ③ 정리 방식
        void BuildClean()
        {
            var del = Card("지우기", "중복 · 큰 파일 · 안 쓰는 파일을 지울 때");
            Combo(del, I18n.T("지우는 방법"), _how, v => _how = v, MainForm.HowNames);
            KitForm.Full(del, Sub("되돌림 상자는 지운 파일을 14일 동안 원래 자리 · 시간 그대로 되돌릴 수 있게 맡아 둡니다. 그동안 빈 공간은 늘지 않습니다. 정크 정리는 다시 만들어지는 임시 파일만 다루므로 바로 지웁니다."));
            var un = Card("안 쓰는 파일", "'마지막 사용' 을 판단하는 기준");
            Combo(un, I18n.T("기준"), _days, v => _days = v, DayLabels);
            Check(un, "마지막으로 연 시간(접근 시간)도 따지기", _access, v => _access = v, "기본은 마지막으로 고친 때만 봅니다. 백신 · 검색 색인이 파일을 읽을 때도 접근 시간이 바뀌어서, 켜면 거의 모든 파일이 최근에 쓴 것으로 보일 수 있습니다.");
            var du = Card("중복 파일", "자동 선택 때 그룹마다 남길 파일");
            Combo(du, I18n.T("남길 파일"), _keep, v => _keep = v, MainForm.KeepRules.Take(4).ToArray());
            var jk = Card("정크 정리 기본 항목", "정크 정리 페이지에서 처음부터 골라 둘 항목 (검사할 때 언제든 바꿀 수 있음)");
            int colW = (BodyW - T.Dpi(48)) / 2;
            var cats = Junk.All();
            for (int i = 0; i < cats.Count; i += 2)   // 두 칸씩 한 줄
            {
                var row = new List<Control>();
                foreach (var c in cats.Skip(i).Take(2))
                {
                    string id = c.Id;
                    var cb = new TCheck(c.Name) { Checked = _junkOn.Contains(id) };
                    cb.CheckedChanged += (o, e) => { if (cb.Checked) _junkOn.Add(id); else _junkOn.Remove(id); };
                    // 칸 폭 고정 (영어로 바뀌면 TCheck 가 글자 폭에 맞춰 줄어들어 두 칸이 어긋나던 것)
                    var cell = new Panel { Size = new Size(colW, cb.Height + T.Dpi(2)), BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(1), 0, T.Dpi(1)) };
                    cb.Location = new Point(0, T.Dpi(1)); cell.Controls.Add(cb);
                    row.Add(cell); _keys.Add(cb);
                }
                KitForm.Full(jk, L.Row(row.ToArray()));
            }
            KitForm.Full(jk, Sub("휴지통 · 메모리 덤프 · 셰이더 · 개발 도구 캐시 · Windows.old 는 기본으로 꺼져 있습니다."));
        }

        // ④ 제외할 폴더
        void BuildExclude()
        {
            Para("백업 · 작업 폴더처럼 건드리면 안 되는 곳을 더해 두면, 큰 파일 · 안 쓰는 파일 · 중복 · 빈 폴더 검사에서 빠지고 지우거나 옮기지도 않습니다. 없으면 건너뛰세요.");
            var ex = Card("제외할 폴더");
            if (_excl.Count == 0) KitForm.Full(ex, Sub("아직 없습니다."));
            foreach (var d in _excl.ToList())
            {
                string dd = d;
                var rm = new TButton("빼기", BtnKind.Normal, "");
                rm.Click += (o, e) => { _excl.RemoveAll(x => x.Equals(dd, StringComparison.OrdinalIgnoreCase)); Build(); };
                KitForm.Full(ex, L.Row(rm, L.Text(d)));
                _keys.Add(rm);
            }
            var add = new TButton("폴더 더하기…", BtnKind.Normal, "");
            add.Click += (o, e) =>
            {
                using (var fb = new FolderBrowserDialog { Description = I18n.T("검사에서 뺄 폴더를 고르세요") })
                    if (fb.ShowDialog(this) == DialogResult.OK) AddExclusion(fb.SelectedPath);
            };
            KitForm.Full(ex, add);
            _keys.Add(add);
        }
        void AddExclusion(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            if (!_excl.Any(x => x.Equals(p, StringComparison.OrdinalIgnoreCase))) _excl.Add(p);
            Build();
        }
        /// <summary>스크린샷용: 내용이 길면 맨 아래로 (true = 스크롤함)</summary>
        internal bool ScrollEnd()
        {
            if (_body.DisplayRectangle.Height <= _body.ClientSize.Height) return false;
            _body.AutoScrollPosition = new Point(0, _body.DisplayRectangle.Height);
            return true;
        }
        internal void TestAddExclusion(string p) => AddExclusion(p);
        public void TestNextChoice() { if (_ki >= 0 && _keys[_ki] is TCombo c) c.SelectedIndex++; }
        internal void TestSetLab(string id, bool on) => _labs[id] = on;

        // ⑤ 실험실
        void BuildLabs()
        {
            var t = T.Cur;
            Para("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.", false, t.Warn).Font = t.Bold;
            Para("모두 기본으로 꺼져 있습니다. 켜 보고 싶은 것만 고르세요 — 고른 것은 '다음' 을 누를 때 적용되고, 설정 › 실험실에서 언제든 끌 수 있습니다.", true);
            var lab = Card("실험실", "Labs");
            foreach (var (id, name, desc, risky) in MainForm.LabItems)
            {
                string lid = id, rk = risky;
                TCheck cb = null;
                cb = Check(lab, "🧪 " + I18n.T(name), _labs[lid], v =>
                {
                    if (v && rk != null && !Labs.On(lid) && !Dialogs.Confirm(this, rk, "켜기", "취소", true)) { cb.Checked = false; return; }
                    _labs[lid] = v;
                }, desc);
            }
            var sys = Card("시스템 튜닝", "Windows 저장소 설정을 바꿉니다. 켤 때 원래 값을 저장해 두고, 끄면 정확히 그대로 되돌립니다.");
            foreach (var x in Labs.SysLabs)
            {
                var sx = x;
                TCheck cb = null;
                cb = Check(sys, "🧪 " + I18n.T(x.Name) + "  " + I18n.T("(시스템)"), _labs[x.Id], v =>
                {
                    if (v && !Labs.On(sx.Id) && !MainForm.SysLabConfirm(this, sx)) { cb.Checked = false; return; }
                    _labs[sx.Id] = v;
                }, x.Desc);
                KitForm.Full(sys, Sub(I18n.T("지금: ") + Labs.Now(x) + (x.Reboot ? "  ·  " + I18n.T("다시 시작해야 적용") : "") + (x.Machine ? "  ·  " + I18n.T("관리자 권한 필요") : "")));
            }
        }

        // ⑥ 준비 완료
        void BuildDone()
        {
            Para("준비가 끝났습니다. 아래는 지금 설정입니다. 모든 값은 설정에서 언제든 바꿀 수 있고, 설정 › 처음 설정 다시 로 이 마법사를 다시 열 수 있습니다.");
            var s = Card("요약");
            void R(string k, string v) { var l = L.Text(v, false, 2000); l.MaximumSize = new Size(Math.Max(T.Dpi(200), BodyW - T.Dpi(220)), 0); KitForm.Row(s, I18n.T(k), l); }
            string[] ll = { "자동 (Windows 언어)", "한국어", "English" };
            R("테마", I18n.T(Kit.ThemeLabel(Kit.Get("theme", "auto"))));
            R("언어", I18n.T(ll[Math.Max(0, Array.IndexOf(Langs, Kit.Get("lang", "auto")))]));
            R("업데이트", Updater.AutoCheck ? I18n.T(Updater.AutoInstall ? "자동 확인 · 닫을 때 자동 설치" : "자동 확인") : I18n.T("자동 확인 끔"));
            R("지우기", I18n.T(MainForm.HowNames[Array.IndexOf(MainForm.Hows, MainForm.How)]));
            R("안 쓰는 파일", I18n.T(DayLabels[DaysNow]) + (Kit.GetBool("unused.access", false) ? " · " + I18n.T("접근 시간도 따짐") : ""));
            R("중복 파일", I18n.T(MainForm.KeepRules[KeepNow]));
            var jn = JunkNow();
            R("정크 기본 항목", I18n.F("{0}개 골라 둠", Junk.All().Count(c => jn.Contains(c.Id))));
            var ex = Finder.Exclusions;
            R("제외할 폴더", ex.Length == 0 ? I18n.T("없음") : I18n.F("폴더 {0}개", ex.Length));
            var on = MainForm.LabItems.Where(x => Labs.On(x.id)).Select(x => I18n.T(x.name)).Concat(Labs.SysLabs.Where(x => Labs.On(x.Id)).Select(x => I18n.T(x.Name))).ToList();
            R("실험실", on.Count == 0 ? I18n.T("모두 꺼짐") : "🧪 " + string.Join(", ", on));
        }

        // ═════════════ 키보드 ═════════════
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => Key(keyData) || base.ProcessCmdKey(ref msg, keyData);

        internal bool Key(Keys k)
        {
            var cur = _ki >= 0 && _ki < _keys.Count ? _keys[_ki] : null;
            switch (k)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Tab: MoveKey(1); return true;
                case Keys.Shift | Keys.Tab: MoveKey(-1); return true;
                case Keys.Down: if (cur is TCombo) return false; MoveKey(1); return true;
                case Keys.Up: if (cur is TCombo) return false; MoveKey(-1); return true;
                case Keys.Space: if (cur is TCheck || cur is TButton) { Press(cur); return true; } return false;
                case Keys.Enter:
                    if (cur is TButton) { Press(cur); return true; }
                    if (cur is TCombo) return false;
                    Next(); return true;
                case Keys.Control | Keys.Enter: case Keys.PageDown: case Keys.Alt | Keys.Right: Next(); return true;
                case Keys.PageUp: case Keys.Alt | Keys.Left: Go(_step - 1); return true;
            }
            return false;
        }

        void MoveKey(int d)
        {
            if (_keys.Count == 0) return;
            if (_ki >= 0 && _ki < _keys.Count) Mark(_keys[_ki], false);
            _ki = _ki < 0 ? (d > 0 ? 0 : _keys.Count - 1) : (_ki + d + _keys.Count) % _keys.Count;
            var c = _keys[_ki];
            Mark(c, true);
            if (c is TCombo) c.Focus(); else _body.Focus();
            _body.ScrollControlIntoView(c);
        }
        static void Mark(Control c, bool on)
        {
            if (c is TCombo) return;   // 콤보는 자기 포커스 테두리를 그림
            c.BackColor = on ? Kit.Mix(T.BackOf(c.Parent), T.Cur.Accent, T.Cur.Dark ? 0.30 : 0.18) : Color.Transparent;
        }
        static readonly MethodInfo OnClickM = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
        static void Press(Control c) => OnClickM.Invoke(c, new object[] { EventArgs.Empty });
    }
}
