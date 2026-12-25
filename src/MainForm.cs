using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace StoraNow
{
    public sealed partial class MainForm : KitForm
    {
        // 검사 결과는 창을 다시 만들어도(테마 · DPI 바뀜) 남도록 정적으로 둔다
        static List<JunkCat> _junk;
        static bool _junkScanned;
        static List<DupGroup> _dupes;
        static List<FEntry> _large, _unused;
        static List<ProgramInfo> _progs;
        static readonly Dictionary<string, DirTree> _trees = new Dictionary<string, DirTree>(StringComparer.OrdinalIgnoreCase);
        static string _mapDir;
        static int _rangeSel;
        static string _customRoot;

        public MainForm() : base(1100, 740)
        {
            AddPage("home", "한눈에", "\uEDA2", BuildHome);
            AddFillPage("junk", "정크 정리", "\uE74D", BuildJunk);
            AddFillPage("dupes", "중복 파일", "\uE8C8", BuildDupes);
            AddFillPage("large", "큰 파일", "\uE7B8", BuildLarge);
            AddFillPage("unused", "안 쓰는 파일", "\uE81C", BuildUnused);
            AddFillPage("empty", "빈 폴더", "\uE8B7", BuildEmpty);
            AddFillPage("programs", "프로그램", "\uE71D", BuildPrograms);
            AddFillPage("map", "폴더 크기", "\uEB05", BuildMap);
            AddFillPage("undo", "되돌림 상자", "\uE7A7", BuildUndo);
            ExtraSettings = BuildMoreSettings;
            AddSettingsPage();
            ApplyJunkSel();
            Shown += (s, e) => { AutoScanJunk(); StartBackground(); };
            // 처음 실행: 설정 마법사 (설정에 완료 표시가 없을 때만, 한 번)
            Shown += (s, e) => { if (FirstRun.Due) BeginInvoke(new Action(() => FirstRun.Run(this))); };
        }

        /// <summary>정크 정리 기본 항목(junk.sel)을 목록에 반영 (처음 설정 마법사에서 바꿨을 때도)</summary>
        internal static void ApplyJunkSel()
        {
            if (_junk == null) _junk = Junk.All();
            var sel = Kit.Get("junk.sel", null);
            if (sel != null) { var on = new HashSet<string>(sel.Split(',')); foreach (var c in _junk) c.Default = on.Contains(c.Id); }
        }

        // 🧪 실험실 › 열 때 정크 미리 검사: 따로 만든 목록을 조용히 검사한 뒤 바꿔 끼움 (그 사이 직접 검사했으면 버림)
        static bool _autoScanning;
        async void AutoScanJunk()
        {
            if (!Labs.On("autoscan") || _junkScanned || _autoScanning || DevShot.On) return;
            _autoScanning = true;
            var cts = new CancellationTokenSource();
            FormClosed += (s, e) => cts.Cancel();
            List<JunkCat> res = null;
            try { res = await Task.Run(() => Labs.ScanJunkQuietly(cts.Token)); } catch { }
            _autoScanning = false;
            if (res == null || _junkScanned || IsDisposed) return;
            foreach (var c in res) { var old = _junk.FirstOrDefault(o => o.Id == c.Id); if (old != null) c.Default = old.Default; }
            _junk = res; _junkScanned = true;
            Kit.Log("열 때 정크 미리 검사: " + Kit.Size(res.Sum(c => c.Size)));
            if (Page == "home" || Page == "junk") RefreshPage();
        }

        static void SaveJunkSel() => Kit.Set("junk.sel", string.Join(",", _junk.Where(c => c.Default).Select(c => c.Id)));

        // ── 공용: 검사 범위 ──
        static List<(string label, string[] roots)> Ranges()
        {
            var r = new List<(string, string[])> { ("내 폴더 (바탕 화면 · 문서 · 받은 파일 · 사진 · 동영상 · 음악)", Finder.UserFolders) };
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)) r.Add((I18n.F("{0} 드라이브 전체", d.Name.TrimEnd('\\')), new[] { d.Name }));
            if (_customRoot != null) r.Add((_customRoot, new[] { _customRoot }));
            r.Add(("폴더 고르기…", null));
            return r;
        }
        TCombo RangeCombo(Action changed = null)
        {
            var rs = Ranges();
            var c = new TCombo(T.Dpi(300), rs.Select(x => (object)x.label).ToArray());
            int sel = _customRoot != null && _rangeSel == -2 ? rs.Count - 2 : Math.Min(Math.Max(0, _rangeSel), rs.Count - 2);
            c.SelectedIndex = sel;
            c.SelectedIndexChanged += (s, e) =>
            {
                if (rs[c.SelectedIndex].roots == null)
                {
                    using (var fb = new FolderBrowserDialog { Description = I18n.T("검사할 폴더를 고르세요") })
                        if (fb.ShowDialog(this) == DialogResult.OK) { _customRoot = fb.SelectedPath; _rangeSel = -2; RefreshPage(); return; }
                    c.SelectedIndex = sel; return;
                }
                _rangeSel = _customRoot != null && c.SelectedIndex == rs.Count - 2 ? -2 : c.SelectedIndex;
                sel = c.SelectedIndex;
                changed?.Invoke();
            };
            return c;
        }
        static string[] CurRoots()
        {
            var rs = Ranges();
            if (_rangeSel == -2 && _customRoot != null) return new[] { _customRoot };
            return rs[Math.Min(Math.Max(0, _rangeSel), rs.Count - 2)].roots;
        }

        static readonly (string label, long size)[] Sizes = { ("1 KB 이상", 1L << 10), ("1 MB 이상", 1L << 20), ("10 MB 이상", 10L << 20), ("50 MB 이상", 50L << 20), ("100 MB 이상", 100L << 20), ("500 MB 이상", 500L << 20), ("1 GB 이상", 1L << 30) };
        static TCombo SizeCombo(string key, int def)
        {
            var c = new TCombo(T.Dpi(130), Sizes.Select(x => (object)x.label).ToArray());
            c.SelectedIndex = (int)Math.Min(Sizes.Length - 1, Kit.GetNum(key, def));
            c.SelectedIndexChanged += (s, e) => Kit.Set(key, c.SelectedIndex);
            return c;
        }

        /// <summary>목록 페이지 틀: 제목 · 설명 + 도구 줄 + 목록(+ 아래 상태 줄)</summary>
        Control ListPage(string title, string desc, TList list, out FlowLayoutPanel tools, out Label status)
        {
            var t = T.Cur;
            var p = new Panel { BackColor = t.Window, Padding = new Padding(T.Dpi(28), T.Dpi(20), T.Dpi(20), T.Dpi(14)) };
            var head = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = t.Window };
            Header(head, title, desc);
            var tl = tools = new FlowLayoutPanel { AutoSize = true, WrapContents = true, BackColor = t.Window, Margin = new Padding(0, 0, 0, T.Dpi(10)) };
            head.Controls.Add(tl);
            status = new Label { Dock = DockStyle.Bottom, Height = T.Fh(30), ForeColor = t.SubText, BackColor = t.Window, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            var frame = new Panel { Dock = DockStyle.Fill, BackColor = t.Border, Padding = new Padding(1) };
            list.Dock = DockStyle.Fill; list.SetRowHeight(30);
            frame.Controls.Add(list);
            p.Controls.Add(frame); p.Controls.Add(status); p.Controls.Add(head);
            p.Resize += (s, e) => tl.MaximumSize = new Size(Math.Max(100, p.ClientSize.Width - p.Padding.Horizontal), 0);
            return p;
        }

        static TButton Btn(string text, BtnKind k = BtnKind.Normal) => new TButton(text, k, "");

        /// <summary>목록을 CSV 로 저장하고 폴더 열기</summary>
        void SaveCsv(string name, string header, IEnumerable<string> lines)
        {
            using (var sf = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "SpaceUp-" + name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" })
            {
                if (sf.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(sf.FileName, header + "\r\n" + string.Join("\r\n", lines) + "\r\n", new System.Text.UTF8Encoding(true)); Kit.Reveal(sf.FileName); }
                catch (Exception ex) { Dialogs.Error(this, ex.Message); }
            }
        }

        /// <summary>고른 파일을 다른 폴더(다른 드라이브도)로 옮기기</summary>
        bool MoveFiles(List<FEntry> files)
        {
            var keep = new HashSet<string>(Finder.NotExcluded(files.Select(f => f.Path)), StringComparer.OrdinalIgnoreCase);
            files = files.Where(f => keep.Contains(f.Path)).ToList();
            if (files.Count == 0) return false;
            string dest;
            using (var fb = new FolderBrowserDialog { Description = I18n.T("옮길 곳을 고르세요 (다른 드라이브도 됩니다)"), ShowNewFolderButton = true, SelectedPath = Kit.Get("move.last", "") })
            {
                if (fb.ShowDialog(this) != DialogResult.OK) return false;
                dest = fb.SelectedPath;
            }
            Kit.Set("move.last", dest);
            long sz = files.Sum(f => f.Size);
            bool other = !string.Equals(Path.GetPathRoot(dest), Path.GetPathRoot(files[0].Path), StringComparison.OrdinalIgnoreCase);
            try
            {
                var di = new DriveInfo(Path.GetPathRoot(dest));
                if (other && di.IsReady && di.AvailableFreeSpace < sz) { Dialogs.Error(this, I18n.F("옮길 곳의 남은 공간({0})이 모자랍니다 ({1} 필요).", Kit.Size(di.AvailableFreeSpace), Kit.Size(sz))); return false; }
            }
            catch { }
            if (!Dialogs.Confirm(this, I18n.F("파일 {0}개 ({1}) 를 옮깁니다.\n→ {2}\n\n같은 이름이 있으면 이름 뒤에 (2) 를 붙입니다.", files.Count, Kit.Size(sz), dest), "옮기기")) return false;
            (int moved, long bytes, int failed) r = (0, 0, 0);
            Dialogs.Progress(this, "옮기는 중", async (pr, ct) => r = await Task.Run(() => Finder.Move(files, dest, ct, pr)));
            Log(I18n.F("파일 {0}개 ({1}) 를 옮김 → {2}", r.moved, Kit.Size(r.bytes), dest));
            Dialogs.Info(this, I18n.F("파일 {0}개 ({1}) 를 옮겼습니다.", r.moved, Kit.Size(r.bytes)) + (r.failed > 0 ? "\n" + I18n.F("사용 중이거나 권한이 없는 파일 {0}개는 옮기지 못했습니다.", r.failed) : ""));
            return r.moved > 0;
        }

        // ── 한눈에 ──
        void BuildHome(FlowLayoutPanel f)
        {
            var t = T.Cur;
            LoadHome();
            Header(f, "저장 공간", "드라이브마다 남은 공간과, 무엇이 공간을 차지하는지 확인하고 정리합니다.");
            bool over = Guards.All.Any(g => g.Over); if (over) GuardCard(f);   // 한도를 넘은 폴더가 있으면 맨 위에
            foreach (var d in DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady))
            {
                long total = d.TotalSize, free = d.AvailableFreeSpace, used = total - d.TotalFreeSpace;
                string name = d.Name.TrimEnd('\\') + (string.IsNullOrEmpty(d.VolumeLabel) ? "" : "  " + d.VolumeLabel);
                double ratio = total > 0 ? used / (double)total : 0;
                var card = new TCard(name, I18n.F("{0} 남음 · 전체 {1} · {2}", Kit.Size(free), Kit.Size(total), d.DriveFormat));
                var bar = new TProgress(T.Dpi(560)) { Value = ratio };
                if (ratio > 0.9) bar.BarColor = t.Danger; else if (ratio > 0.8) bar.BarColor = t.Warn;
                Full(card, bar);
                Full(card, L.Text(I18n.F("{0} 사용 중 ({1}%)", Kit.Size(used), (int)Math.Round(ratio * 100)), true));
                var map = Btn("폴더 크기"); string root = d.Name;
                map.Click += (s, e) => { _mapDir = root; ShowPage("map"); };
                var big = Btn("큰 파일");
                big.Click += (s, e) => { var rs = Ranges(); int i = rs.FindIndex(x => x.roots != null && x.roots.Length == 1 && x.roots[0] == root); if (i >= 0) _rangeSel = i; ShowPage("large"); };
                Full(card, L.Row(map, big));
                DriveExtras(card, d.Name);
                f.Controls.Add(card);
            }
            var jc = new TCard("빠른 정리", "임시 파일 · 캐시 · 오류 보고서 · 업데이트 찌꺼기처럼 지워도 되는 파일");
            string sum = _junkScanned ? I18n.F("지울 수 있는 파일 {0} (선택한 항목 {1})", Kit.Size(_junk.Sum(c => c.Size)), Kit.Size(_junk.Where(c => c.Default).Sum(c => c.Size))) : I18n.T("아직 검사하지 않았습니다.");
            Full(jc, L.Text(sum));
            long histTotal = History().Sum(h => h.bytes);
            if (histTotal > 0) Full(jc, Sub(I18n.F("지금까지 SpaceUp 으로 확보한 공간: {0}", Kit.Size(histTotal))));
            var go = Btn(_junkScanned ? "정크 정리 열기" : "지금 검사", BtnKind.Primary);
            go.Click += (s, e) => { ShowPage("junk"); if (!_junkScanned) ScanJunk(); };
            Full(jc, Actions(go));
            f.Controls.Add(jc);
            WeekCard(f); if (!over) GuardCard(f);
            var more = new TCard("더 찾아보기");
            var b1 = Btn("중복 파일"); b1.Click += (s, e) => ShowPage("dupes");
            var b2 = Btn("안 쓰는 파일"); b2.Click += (s, e) => ShowPage("unused");
            var b3 = Btn("프로그램 크기"); b3.Click += (s, e) => ShowPage("programs");
            Full(more, L.Row(b1, b2, b3));
            f.Controls.Add(more);
            if (Labs.On("sysfiles")) f.Controls.Add(SysFilesCard());
            if (Labs.On("diskhealth")) f.Controls.Add(DiskHealthCard());
        }

        // 🧪 실험실 › 디스크 상태 (읽기 전용)
        static List<Labs.DiskInfo> _disks; static bool _disksLoading; static string _disksErr;
        TCard DiskHealthCard()
        {
            var c = new TCard("🧪 디스크 상태", "Windows 가 알려 주는 디스크 건강 · 온도 · 수명 (값은 장치마다 다를 수 있음)");
            if (_disks == null)
            {
                Full(c, Sub("불러오는 중…"));
                if (!_disksLoading)
                {
                    _disksLoading = true;
                    Task.Run(() => Labs.Disks()).ContinueWith(tk =>
                    {
                        _disksLoading = false; _disksErr = tk.IsFaulted ? tk.Exception.GetBaseException().Message : null;
                        _disks = tk.IsFaulted ? new List<Labs.DiskInfo>() : tk.Result;
                        try { if (!IsDisposed) BeginInvoke(new Action(() => { if (Page == "home") RefreshPage(); })); } catch { }
                    });
                }
                return c;
            }
            var t = T.Cur;
            if (_disks.Count == 0) Full(c, Sub(_disksErr ?? I18n.T("디스크 정보를 읽지 못했습니다.")));
            foreach (var d in _disks)
            {
                var parts = new List<string> { d.Media + (d.Bus.Length > 0 ? " · " + d.Bus : ""), Kit.Size(d.Size), I18n.T(d.Health) };
                if (d.Temp != null) parts.Add(d.Temp + "°C");
                if (d.Wear != null) parts.Add(I18n.F("수명 {0}% 사용", d.Wear));
                if (d.Hours != null) parts.Add(I18n.F("{0}시간 켜짐", d.Hours.Value.ToString("N0")));
                if (d.ReadErrors > 0) parts.Add(I18n.F("고치지 못한 읽기 오류 {0}", d.ReadErrors));
                var v = L.Text(string.Join(" · ", parts));
                if (d.Warn) v.ForeColor = t.Warn;
                Row(c, d.Name, v);
            }
            if (_disks.Any(d => d.Warn)) Full(c, L.Color_(I18n.T("주의가 필요한 디스크가 있습니다. 중요한 파일을 먼저 다른 곳에 백업하세요."), t.Warn, true));
            var re = Btn("다시 읽기"); re.Click += (s, e) => { _disks = null; RefreshPage(); };
            Full(c, re);
            return c;
        }

        // 🧪 실험실 › 시스템 큰 파일
        static List<Labs.SysFile> _sys; static bool _sysLoading;
        TCard SysFilesCard()
        {
            var c = new TCard("🧪 시스템 큰 파일", "Windows 가 쓰는 큰 파일입니다. 정크 정리로는 줄지 않고, 설정을 바꿔야 줄어듭니다.");
            if (_sys == null)
            {
                Full(c, Sub("불러오는 중…"));
                if (!_sysLoading)
                {
                    _sysLoading = true;
                    Task.Run(() => Labs.SystemFiles()).ContinueWith(tk =>
                    {
                        _sysLoading = false; _sys = tk.IsFaulted ? new List<Labs.SysFile>() : tk.Result;
                        try { if (!IsDisposed) BeginInvoke(new Action(() => { if (Page == "home") RefreshPage(); })); } catch { }
                    });
                }
                return c;
            }
            foreach (var x in _sys)
                Row(c, I18n.T(x.Name), L.Stack(L.Text(x.Exists ? Kit.Size(x.Size) : I18n.T(x.Id == "restore" ? "알 수 없음" : "없음")), Sub(x.Desc)));
            bool hib = _sys.Any(x => x.Id == "hiberfil" && x.Exists);
            var hb = Btn(hib ? "최대 절전 끄기" : "최대 절전 켜기");
            hb.Click += (s, e) =>
            {
                if (!Kit.IsAdmin) { Dialogs.Error(this, "관리자 권한이 필요합니다."); return; }
                string q = hib ? "최대 절전을 끕니다 (powercfg /h off).\nhiberfil.sys 가 지워지고, 빠른 시작과 '최대 절전' 메뉴도 함께 꺼집니다. 다시 켜려면 이 버튼을 다시 누르세요."
                               : "최대 절전을 켭니다 (powercfg /h on). hiberfil.sys 가 다시 만들어집니다.";
                if (!Dialogs.Confirm(this, q, hib ? "끄기" : "켜기", "취소", hib)) return;
                if (hib) Kit.Set("lab.bak.hibernate", "on");   // StoraNow 가 껐다는 기록: 모두 되돌리기 · 제거 때 다시 켬
                int code = Labs.SetHibernate(!hib, out string output);
                if (!hib && code == 0) Kit.Set("lab.bak.hibernate", "");   // 직접 다시 켰으면 되돌릴 것 없음
                if (hib && code != 0) Kit.Set("lab.bak.hibernate", "");
                Log(hib ? "최대 절전 끔 (powercfg /h off)" : "최대 절전 켬 (powercfg /h on)");
                if (code != 0) Dialogs.Error(this, I18n.F("powercfg 가 실패했습니다 (코드 {0}).", code) + "\n" + (output ?? "").Trim());
                _sys = null; RefreshPage();
            };
            var vm = Btn("가상 메모리 설정"); vm.Click += (s, e) => Kit.Open("SystemPropertiesPerformance.exe");
            var sp = Btn("시스템 보호 설정"); sp.Click += (s, e) => Kit.Open("SystemPropertiesProtection.exe");
            var re = Btn("다시 읽기"); re.Click += (s, e) => { _sys = null; RefreshPage(); };
            Full(c, L.Row(hb, vm, sp, re));
            return c;
        }

        // ── 정크 정리 ──
        TList _junkList; Label _junkStatus; TButton _junkClean;
        Control BuildJunk()
        {
            var t = T.Cur;
            var list = _junkList = new TList { Checkable = true, Sortable = false };
            list.Col("항목", 300).Col("크기", 100, 1).Col("파일", 80, 1).Col("설명", 520);
            var page = ListPage("정크 정리", "지워도 되는 파일만 고릅니다. 사용 중인 파일은 건너뜁니다." + (Kit.IsAdmin || DevShot.On ? "" : " (관리자 권한이 없어 일부 항목은 검사만 됩니다)"), list, out var tools, out _junkStatus);
            var scan = Btn("검사"); scan.Click += (s, e) => ScanJunk();
            _junkClean = Btn("정리", BtnKind.Primary); _junkClean.Click += (s, e) => CleanJunk();
            var dism = Btn("Windows 구성 요소 정리"); dism.Click += (s, e) => RunDism();
            tools.Controls.Add(scan); tools.Controls.Add(_junkClean); tools.Controls.Add(dism);
            list.CheckedChanged += () => { foreach (var r in list.Rows) if (r.Tag is JunkCat c) c.Default = r.Checked; SaveJunkSel(); JunkStatus(); };
            list.RowActivated += r => { if (r.Tag is JunkCat c && c.Items.Count > 0 && c.Id != "winold") Kit.Reveal(c.Items[0]); };
            FillJunk();
            return page;
        }
        void FillJunk()
        {
            if (_junkList == null || _junkList.IsDisposed) return;
            var t = T.Cur;
            var rows = new List<TRow>();
            foreach (var g in _junk.GroupBy(c => c.Group))
            {
                rows.Add(new TRow(null, I18n.T(g.Key), _junkScanned ? Kit.Size(g.Sum(c => c.Size)) : "", "", "") { Header = true });
                foreach (var c in g)
                {
                    bool locked = c.NeedsAdmin && !Kit.IsAdmin;
                    string size = !_junkScanned ? "—" : c.Size > 0 ? Kit.Size(c.Size) : "0";
                    string desc = I18n.T(c.Desc) + (c.Note != null ? "  · " + I18n.T(c.Note) : "");
                    rows.Add(new TRow(c, I18n.T(c.Name), size, _junkScanned ? c.Count.ToString("N0") : "", desc) { Checked = c.Default, Fore = locked ? t.SubText : (Color?)null }.K(c.Name, c.Size, c.Count, c.Desc));
                }
            }
            _junkList.SetRows(rows);
            JunkStatus();
        }
        void JunkStatus()
        {
            if (_junkStatus == null || _junkStatus.IsDisposed) return;
            var on = _junk.Where(c => c.Default).ToList();
            _junkStatus.Text = _junkScanned ? I18n.F("선택한 항목 {0}개 · {1} 정리 가능", on.Count, Kit.Size(on.Sum(c => c.Size))) : I18n.T("'검사' 를 누르면 지울 수 있는 크기를 계산합니다.");
            if (_junkClean != null) _junkClean.Enabled = _junkScanned && on.Any(c => c.Size > 0 || c.Id == "recycle" && c.Count > 0);
        }
        void ScanJunk()
        {
            Dialogs.Progress(this, "정크 검사", async (pr, ct) => await Task.Run(() =>
            {
                for (int i = 0; i < _junk.Count; i++)
                {
                    pr(i / (double)_junk.Count, _junk[i].Name);
                    try { Junk.Scan(_junk[i], ct); } catch (OperationCanceledException) { throw; } catch (Exception ex) { _junk[i].Note = ex.Message; }
                }
                pr(1, null);
            }));
            _junkScanned = true;
            FillJunk();
        }
        void CleanJunk()
        {
            var on = _junk.Where(c => c.Default && (c.Size > 0 || c.Count > 0)).ToList();
            if (on.Count == 0) return;
            string extra = on.Any(c => c.Id == "winold") ? "\n\n" + I18n.T("Windows.old 를 지우면 이전 Windows 로 되돌릴 수 없습니다.") : "";
            bool box = Kit.GetBool("junk.box", false); TCheck ck = null; bool some = on.Any(Junk.Boxable), special = on.Any(c => !Junk.Boxable(c));
            if (Dialogs.Custom(this, null, I18n.F("{0}개 항목 · {1} 를 정리합니다. 이 파일들은 휴지통을 거치지 않고 바로 지워집니다.", on.Count, Kit.Size(on.Sum(c => c.Size))) + extra, new[] { "정리", "취소" }, b =>
            {
                if (!some) return;
                ck = new TCheck("바로 지우지 않고 되돌림 상자에 먼저 담기") { Checked = box, Margin = new Padding(0, T.Dpi(8), 0, 0) }; b.Body.Controls.Add(ck);
                b.Body.Controls.Add(L.Text(BoxText(UndoBox.Days) + (special ? "\n" + I18n.T("휴지통 비우기와 Windows.old 는 담을 수 없어 바로 지웁니다.") : ""), true, 480));
            }, 560) != 0) return;
            box = ck != null && ck.Checked; if (ck != null && box != Kit.GetBool("junk.box", false)) Kit.Set("junk.box", box);
            if (on.Any(c => c.Id == "winold" || c.Id == "dumps" && !box) && !Dialogs.Confirm(this, I18n.T("고른 항목에 되살릴 수 없는 것이 있습니다:") + "\n" + string.Join("\n", on.Where(c => c.Id == "winold" || c.Id == "dumps" && !box).Select(c => "· " + I18n.T(c.Name) + "  " + Kit.Size(c.Size))), "정리", "취소", true)) return;
            long boxed = 0;
            long freed = 0; int skipped = 0;
            Dialogs.Progress(this, "정리 중", async (pr, ct) => await Task.Run(() =>
            {
                for (int i = 0; i < on.Count; i++)
                {
                    pr(i / (double)on.Count, on[i].Name);
                    bool ib = box && Junk.Boxable(on[i]);
                    var r = Junk.Clean(on[i], ct, m => pr(-1, m), ib);
                    if (ib) boxed += r.freed; else freed += r.freed; skipped += r.skipped;
                    Junk.Scan(on[i], ct);
                }
            }));
            _home = null;
            Log(I18n.F("정크 정리 · {0} 확보 (건너뜀 {1}개)", Kit.Size(freed), skipped) + (boxed > 0 ? " · " + I18n.F("되돌림 상자에 {0}", Kit.Size(boxed)) : ""), freed);
            FillJunk();
            Dialogs.Info(this, (boxed > 0 ? I18n.F("{0} 를 되돌림 상자에 담았습니다. 상자를 비워야 빈 공간이 늘어납니다.", Kit.Size(boxed)) + (freed > 0 ? "\n" : "") : "") + (freed > 0 || boxed == 0 ? I18n.F("{0} 를 확보했습니다.", Kit.Size(freed)) : "") + (skipped > 0 ? "\n" + I18n.F("사용 중이거나 권한이 없는 파일 {0}개는 건너뛰었습니다.", skipped) : ""));
        }
        void RunDism()
        {
            if (!Kit.IsAdmin) { Dialogs.Error(this, "관리자 권한이 필요합니다."); return; }
            if (!Dialogs.Confirm(this, "Windows 가 보관 중인 업데이트 이전 구성 요소를 정리합니다 (DISM /StartComponentCleanup).\n몇 분에서 수십 분 걸릴 수 있고, 정리한 업데이트는 제거할 수 없게 됩니다.", "시작")) return;
            int code = -1; string output = null;
            Dialogs.Progress(this, "구성 요소 정리", async (pr, ct) => { pr(0.05, "DISM 실행 중… (창을 닫지 마세요)"); code = await Task.Run(() => Junk.ComponentCleanup(out output)); }, false);
            if (code == 0) Dialogs.Info(this, "구성 요소 정리를 마쳤습니다.");
            else Dialogs.Error(this, I18n.F("DISM 이 실패했습니다 (코드 {0}).", code) + "\n" + (output ?? "").Trim().Split('\n').LastOrDefault());
        }

        // 정리 기록: 시각 \t 내용 \t 확보한 바이트 (예전 줄은 바이트 칸이 없음)
        static string HistPath => Path.Combine(Kit.DataDir, "history.tsv");
        static void Log(string s, long bytes = 0) { Kit.Log(s); try { File.AppendAllText(HistPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\t" + s.Replace('\t', ' ').Replace('\n', ' ') + "\t" + bytes + Environment.NewLine); } catch { } }
        static List<(string when, string what, long bytes)> History()
        {
            var res = new List<(string, string, long)>();
            try
            {
                if (File.Exists(HistPath))
                    foreach (var l in File.ReadAllLines(HistPath))
                    {
                        var p = l.Split('\t');
                        if (p.Length < 2) continue;
                        res.Add((p[0], p[1], p.Length > 2 && long.TryParse(p[2], out var b) ? b : 0));
                    }
            }
            catch { }
            return res;
        }

        // ── 중복 파일 ──
        Control BuildDupes()
        {
            var list = new TList { Checkable = true, Sortable = false };
            list.Col("이름", 300).Col("크기", 100, 1).Col("수정한 날", 140).Col("폴더", 460);
            var page = ListPage("중복 파일", "내용이 완전히 같은 파일을 찾습니다 (크기 → 앞뒤 일부 → 전체 해시 비교). 그룹마다 하나는 꼭 남깁니다.", list, out var tools, out var status);
            var range = RangeCombo();
            var min = SizeCombo("dupes.min", 1);
            var scan = Btn("검사", BtnKind.Primary);
            var keepRule = new TCombo(T.Dpi(230), KeepRules.Select(x => (object)I18n.T(x)).ToArray());
            keepRule.SelectedIndex = (int)Math.Min(KeepRules.Length - 1, Math.Max(0, Kit.GetNum("dupes.keep", 0)));
            keepRule.SelectedIndexChanged += (s, e) => { if (keepRule.SelectedIndex != 4) Kit.Set("dupes.keep", keepRule.SelectedIndex); };
            var auto = Btn("자동 선택");
            var del = Btn("선택 지우기");
            var link = Btn("하드 링크로 합치기");
            var csv = Btn("CSV 내보내기");
            tools.Controls.AddRange(new Control[] { range, min, scan, keepRule, auto, del, link, csv });
            var look = Btn("미리 열기"); tools.Controls.Add(look); HookPeek(list, look);
            var similar = Btn("닮은 사진 고르기…"); tools.Controls.Add(similar); similar.Click += (s, e) => PickPhotos();
            void Fill()
            {
                var rows = new List<TRow>();
                if (_dupes != null)
                    foreach (var g in _dupes)
                    {
                        rows.Add(new TRow(g, I18n.F("같은 파일 {0}개 · 낭비 {1}", g.Files.Count, Kit.Size(g.Waste)), Kit.Size(g.Size), "", "") { Header = true });
                        foreach (var fe in g.Files) rows.Add(new TRow(fe, Path.GetFileName(fe.Path), Kit.Size(fe.Size), fe.Write.ToString("yyyy-MM-dd HH:mm"), Path.GetDirectoryName(fe.Path)) { Checked = false });
                    }
                list.SetRows(rows);
                Status();
            }
            void Status()
            {
                if (_dupes == null) { status.Text = I18n.T("검사 범위와 최소 크기를 고르고 '검사' 를 누르세요."); return; }
                var ch = list.CheckedRows.Where(r => r.Tag is FEntry).ToList();
                status.Text = I18n.F("중복 묶음 {0}개 · 낭비 {1}", _dupes.Count, Kit.Size(_dupes.Sum(g => g.Waste))) + (_dupesCloud.Length > 0 ? " · " + _dupesCloud : "")
                    + (ch.Count > 0 ? "   ·   " + I18n.F("선택 {0}개 ({1})", ch.Count, Kit.Size(ch.Sum(r => ((FEntry)r.Tag).Size))) : "");
                del.Enabled = ch.Count > 0; link.Enabled = ch.Count > 0; look.Enabled = _dupes.Count > 0; auto.Enabled = csv.Enabled = _dupes.Count > 0;
            }
            list.CheckedChanged += Status;
            list.RowActivated += r => { if (r.Tag is FEntry fe) Kit.Reveal(fe.Path); };
            scan.Click += (s, e) =>
            {
                var roots = CurRoots(); long m = Sizes[min.SelectedIndex].size;
                List<DupGroup> res = null;
                if (Dialogs.Progress(this, "중복 파일 검사", async (pr, ct) => res = await Task.Run(() => Finder.Dupes(roots, m, ct, pr)))) { _dupes = res; _dupesCloud = Safe.CloudSkipped > 0 ? CloudNote() : ""; Fill(); }
            };
            auto.Click += (s, e) =>
            {
                // 묶음마다 규칙에 맞는 파일 하나만 남기고 나머지 선택
                int rule = keepRule.SelectedIndex; string folder = null;
                if (rule == 4)
                {
                    using (var fb = new FolderBrowserDialog { Description = I18n.T("이 폴더 안의 파일을 남깁니다") })
                    {
                        if (fb.ShowDialog(this) != DialogResult.OK) return;
                        folder = fb.SelectedPath.TrimEnd('\\') + "\\";
                    }
                }
                string dl = Path.Combine(Finder.Home, "Downloads");
                string keep = null; int skippedGroups = 0;
                foreach (var r in list.Rows)
                {
                    if (r.Header)
                    {
                        var g = (DupGroup)r.Tag; var fs = g.Files;
                        FEntry? k;
                        switch (rule)
                        {
                            case 1: k = fs.OrderBy(x => x.Write).ThenBy(x => x.Path.Length).First(); break;
                            case 2: k = fs.OrderByDescending(x => x.Write).ThenBy(x => x.Path.Length).First(); break;
                            case 3: k = fs.OrderBy(x => x.Path.Length).ThenBy(x => x.Write).First(); break;
                            case 4: var inF = fs.Where(x => x.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Write).ToList(); k = inF.Count > 0 ? inF[0] : (FEntry?)null; if (k == null) skippedGroups++; break;
                            default:
                                // 같은 파일은 받은 파일 폴더 밖의 가장 오래된(원본일) 것을 남김
                                k = fs.OrderBy(x => x.Path.StartsWith(dl, StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenBy(x => x.Write).ThenBy(x => x.Path.Length).First();
                                break;
                        }
                        keep = k?.Path;
                        continue;
                    }
                    if (r.Tag is FEntry fe) r.Checked = keep != null && !string.Equals(fe.Path, keep, StringComparison.OrdinalIgnoreCase);
                }
                list.RefreshRows(); Status();
                if (skippedGroups > 0) Dialogs.Info(this, I18n.F("고른 폴더에 파일이 없는 묶음 {0}개는 선택하지 않았습니다.", skippedGroups));
            };
            csv.Click += (s, e) =>
            {
                var lines = new List<string>(); int gi = 0;
                foreach (var g in _dupes ?? new List<DupGroup>()) { gi++; foreach (var fe in g.Files) lines.Add(gi + "," + Finder.Csv(fe.Path) + "," + fe.Size + "," + fe.Write.ToString("yyyy-MM-dd HH:mm") + "," + (g.Hash ?? "")); }
                SaveCsv("duplicates", "\"Group\",\"Path\",\"Size\",\"Modified\",\"Hash\"", lines);
            };
            del.Click += (s, e) =>
            {
                var pick = SafePick(list);
                if (pick == null) return;
                pick = StillKept(pick); if (pick.Count == 0) return;
                if (RemoveFiles(pick, "중복 파일", out int n, out long freed))
                {
                    var gone = new HashSet<string>(pick.Where(x => !File.Exists(x.Path)).Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
                    foreach (var g in _dupes) g.Files.RemoveAll(x => gone.Contains(x.Path));
                    _dupes.RemoveAll(g => g.Files.Count < 2);
                    LogRemoved(I18n.F("중복 파일 {0}개 지움 · {1}", n, Kit.Size(freed)), freed);
                    Fill();
                }
            };
            link.Click += (s, e) =>
            {
                var pick = SafePick(list);
                if (pick == null) return;
                var okp = new HashSet<string>(Finder.NotExcluded(pick.Select(x => x.Path)), StringComparer.OrdinalIgnoreCase);
                pick = StillKept(pick.Where(x => okp.Contains(x.Path) && Finder.Same(x)).ToList());
                if (pick.Count == 0) return;
                if (!Dialogs.Confirm(this, I18n.F("선택한 {0}개 파일을 남는 파일의 하드 링크로 바꿉니다. 내용은 그대로 보이지만 공간은 한 번만 차지합니다.\n(같은 드라이브에서만 됩니다. 한쪽을 고치면 다른 쪽도 함께 바뀝니다)", pick.Count), "합치기")) return;
                int n = 0; long saved = 0;
                foreach (var g in _dupes)
                {
                    var others = g.Files.Where(x => pick.Any(p => p.Path == x.Path)).Select(x => x.Path).ToList();
                    if (others.Count == 0) continue;
                    var keep = g.Files.First(x => !others.Contains(x.Path) && Finder.Same(x)).Path;
                    int k = Finder.HardLink(keep, others);
                    n += k; saved += k * g.Size;
                    g.Files.RemoveAll(x => others.Contains(x.Path));
                }
                _dupes.RemoveAll(g => g.Files.Count < 2);
                Log(I18n.F("하드 링크로 합침 {0}개 · {1}", n, Kit.Size(saved)), saved);
                Fill();
                Dialogs.Info(this, I18n.F("{0}개 파일을 하드 링크로 합쳤습니다.", n));
            };
            Fill();
            return page;
        }

        static string _dupesCloud = "";
        /// <summary>묶음마다 남길 파일이 검사 때 그대로 있는지 다시 확인. 없거나 바뀐 묶음의 것은 뺌</summary>
        List<FEntry> StillKept(List<FEntry> pick)
        {
            var on = new HashSet<string>(pick.Select(p => p.Path), StringComparer.OrdinalIgnoreCase); var bad = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in _dupes) if (g.Files.Any(x => on.Contains(x.Path)) && !g.Files.Any(x => !on.Contains(x.Path) && Finder.Same(x))) foreach (var x in g.Files) bad.Add(x.Path);
            if (bad.Count > 0) Dialogs.Info(this, "남길 파일이 그새 바뀌었거나 없어진 묶음은 건너뜁니다. 다시 검사하세요.");
            return pick.Where(p => !bad.Contains(p.Path)).ToList();
        }
        internal static readonly string[] KeepRules = { "남길 파일: 자동 (원본으로 보이는 것)", "남길 파일: 가장 오래된 것", "남길 파일: 가장 최근 것", "남길 파일: 경로가 가장 짧은 것", "남길 파일: 고른 폴더 안의 것…" };
        /// <summary>선택한 중복 파일 (묶음마다 하나는 남는지 확인)</summary>
        List<FEntry> SafePick(TList list)
        {
            var res = new List<FEntry>(); bool all = false;
            DupGroup g = null; var cur = new List<TRow>();
            void Flush() { if (g == null) return; var ch = cur.Where(r => r.Checked).ToList(); if (ch.Count == cur.Count) { all = true; ch = ch.Skip(1).ToList(); } res.AddRange(ch.Select(r => (FEntry)r.Tag)); }
            foreach (var r in list.Rows)
            {
                if (r.Header) { Flush(); g = (DupGroup)r.Tag; cur.Clear(); continue; }
                cur.Add(r);
            }
            Flush();
            if (all && !Dialogs.Confirm(this, "어떤 묶음은 모든 파일이 선택되어 있습니다. 그 묶음에서는 첫 파일 하나를 남깁니다.", "계속")) return null;
            return res.Count == 0 ? null : res;
        }

        // ── 큰 파일 · 안 쓰는 파일 ──
        static readonly Dictionary<string, string> _cloudNote = new Dictionary<string, string>();
        Control FileListPage(string key, string title, string desc, bool unused)
        {
            var list = new TList { Checkable = true };
            list.Col("이름", 300).Col("크기", 100, 1).Col(unused ? "마지막 수정" : "수정한 날", 140).Col("폴더", 460);
            var page = ListPage(title, desc, list, out var tools, out var status);
            var range = RangeCombo();
            var min = SizeCombo(key + ".min", unused ? 2 : 4);
            TCombo days = null;
            var dayOpts = new[] { 90, 180, 365, 730, 1095 };
            if (unused)
            {
                days = new TCombo(T.Dpi(140), "3개월 넘게", "6개월 넘게", "1년 넘게", "2년 넘게", "3년 넘게");
                days.SelectedIndex = (int)Kit.GetNum("unused.days", 2);
                days.SelectedIndexChanged += (s, e) => Kit.Set("unused.days", days.SelectedIndex);
            }
            var scan = Btn("검사", BtnKind.Primary);
            var del = Btn("선택 지우기");
            var move = Btn("옮기기…");
            var open = Btn("위치 열기");
            var kind = new TCombo(T.Dpi(170), Finder.Kinds.Select(x => (object)I18n.T(x.name)).ToArray());
            kind.SelectedIndex = (int)Math.Min(Finder.Kinds.Length - 1, Math.Max(0, Kit.GetNum(key + ".kind", 0)));
            var csv = Btn("CSV 내보내기"); var look = Btn("미리 열기"); HookPeek(list, look);
            tools.Controls.Add(range); if (days != null) tools.Controls.Add(days); tools.Controls.Add(min);
            tools.Controls.AddRange(new Control[] { scan, look, del, move, open, kind, csv });
            List<FEntry> Data() => unused ? _unused : _large;
            List<FEntry> Filtered() => Data()?.Where(fe => Finder.OfKind(fe.Path, kind.SelectedIndex)).ToList();
            void Fill()
            {
                var d = Filtered();
                var rows = new List<TRow>();
                if (d != null)
                    foreach (var fe in d)
                    {
                        var when = unused ? LastUse(fe) : fe.Write;
                        rows.Add(new TRow(fe, Path.GetFileName(fe.Path), Kit.Size(fe.Size), when.ToString("yyyy-MM-dd"), Path.GetDirectoryName(fe.Path)).K(Path.GetFileName(fe.Path), fe.Size, when, fe.Path));
                    }
                list.SetRows(rows);
                Status();
            }
            void Status()
            {
                var d = Filtered();
                if (d == null) { status.Text = I18n.T("검사 범위를 고르고 '검사' 를 누르세요."); del.Enabled = move.Enabled = open.Enabled = csv.Enabled = look.Enabled = false; return; }
                var ch = list.CheckedRows.ToList();
                status.Text = I18n.F("{0}개 · {1}", d.Count, Kit.Size(d.Sum(x => x.Size))) + (d.Count != Data().Count ? "  " + I18n.F("(전체 {0}개 중)", Data().Count) : "") + (ch.Count > 0 ? "   ·   " + I18n.F("선택 {0}개 ({1})", ch.Count, Kit.Size(ch.Sum(r => ((FEntry)r.Tag).Size))) : "") + (_cloudNote.TryGetValue(key, out var cn) ? "   ·   " + cn : "");
                del.Enabled = move.Enabled = ch.Count > 0; open.Enabled = csv.Enabled = look.Enabled = d.Count > 0;
            }
            list.CheckedChanged += Status;
            list.RowActivated += r => Kit.Reveal(((FEntry)r.Tag).Path);
            open.Click += (s, e) => { var r = list.SelectedRows.FirstOrDefault() ?? list.CheckedRows.FirstOrDefault(); if (r != null) Kit.Reveal(((FEntry)r.Tag).Path); };
            scan.Click += (s, e) =>
            {
                var roots = CurRoots(); long m = Sizes[min.SelectedIndex].size; int dd = unused ? dayOpts[days.SelectedIndex] : 0;
                List<FEntry> res = null; int seen = 0;
                if (Dialogs.Progress(this, title, async (pr, ct) => res = await Task.Run(() =>
                {
                    Action<string> onDir = dir => { if ((Interlocked.Increment(ref seen) & 255) == 0) pr(-1, I18n.F("폴더 {0}개 확인 · {1}", seen, dir)); };
                    return unused ? Finder.Unused(roots, dd, m, ct, onDir, Kit.GetBool("unused.access", false)) : Finder.Large(roots, m, 1000, ct, onDir);
                })))
                { if (unused) _unused = res; else _large = res; if (Safe.CloudSkipped > 0) _cloudNote[key] = CloudNote(); else _cloudNote.Remove(key); Fill(); }
            };
            kind.SelectedIndexChanged += (s, e) => { Kit.Set(key + ".kind", kind.SelectedIndex); Fill(); };
            del.Click += (s, e) =>
            {
                var pick = list.CheckedRows.Select(r => (FEntry)r.Tag).ToList();
                if (RemoveFiles(pick, title, out int n, out long freed))
                {
                    Data().RemoveAll(x => !File.Exists(x.Path));
                    LogRemoved(I18n.F("{0}: {1}개 지움 · {2}", I18n.T(title), n, Kit.Size(freed)), freed);
                    Fill();
                }
            };
            move.Click += (s, e) =>
            {
                if (MoveFiles(list.CheckedRows.Select(r => (FEntry)r.Tag).ToList())) { Data().RemoveAll(x => !File.Exists(x.Path)); Fill(); }
            };
            csv.Click += (s, e) => SaveCsv(key, "\"Path\",\"Size\",\"Modified\",\"Accessed\"",
                (Filtered() ?? new List<FEntry>()).Select(fe => Finder.Csv(fe.Path) + "," + fe.Size + "," + fe.Write.ToString("yyyy-MM-dd HH:mm") + "," + fe.Access.ToString("yyyy-MM-dd HH:mm")));
            Fill();
            return page;
        }
        // ── 빈 폴더 ──
        static List<(string path, int subdirs, DateTime write)> _empty;
        Control BuildEmpty()
        {
            var list = new TList { Checkable = true };
            list.Col("이름", 260).Col("안의 빈 폴더", 110, 1).Col("수정한 날", 130).Col("위치", 480);
            var page = ListPage("빈 폴더", "파일이 하나도 없는 폴더를 찾습니다 (안에 빈 폴더만 있어도 포함). 숨김 · 시스템 폴더와 .git 같은 프로그램 폴더는 건드리지 않습니다.", list, out var tools, out var status);
            var range = RangeCombo();
            var scan = Btn("검사", BtnKind.Primary);
            var all = Btn("모두 선택");
            var del = Btn("선택 지우기");
            tools.Controls.AddRange(new Control[] { range, scan, all, del });
            void Fill()
            {
                list.SetRows((_empty ?? new List<(string, int, DateTime)>()).Select(x => new TRow(x.path, Path.GetFileName(x.path), x.subdirs > 0 ? x.subdirs.ToString("N0") : "", x.write == DateTime.MinValue ? "" : x.write.ToString("yyyy-MM-dd"), Path.GetDirectoryName(x.path)).K(Path.GetFileName(x.path), x.subdirs, x.write, x.path)));
                Status();
            }
            void Status()
            {
                if (_empty == null) { status.Text = I18n.T("검사 범위를 고르고 '검사' 를 누르세요."); del.Enabled = all.Enabled = false; return; }
                int ch = list.CheckedRows.Count();
                status.Text = I18n.F("빈 폴더 {0}개", _empty.Count) + (ch > 0 ? "   ·   " + I18n.F("선택 {0}개", ch) : "");
                del.Enabled = ch > 0; all.Enabled = _empty.Count > 0;
            }
            list.CheckedChanged += Status;
            list.RowActivated += r => Kit.Open((string)r.Tag);
            all.Click += (s, e) => list.CheckAll(true);
            scan.Click += (s, e) =>
            {
                var roots = CurRoots(); int seen = 0;
                List<(string, int, DateTime)> res = null;
                if (Dialogs.Progress(this, "빈 폴더", async (pr, ct) => res = await Task.Run(() => Finder.EmptyDirs(roots, ct, d => { if ((Interlocked.Increment(ref seen) & 127) == 0) pr(-1, I18n.F("폴더 {0}개 확인 · {1}", seen, d)); }))))
                { _empty = res; Fill(); }
            };
            del.Click += (s, e) =>
            {
                var pick = list.CheckedRows.Select(r => (string)r.Tag).ToList();
                if (pick.Count == 0) return;
                bool box = How != "recycle"; UndoBox.Result res = null;   // 바로 삭제를 골랐어도 빈 폴더는 공간을 차지하지 않으므로 상자에 담음
                if (!Dialogs.Confirm(this, I18n.F(box ? "빈 폴더 {0}개를 되돌림 상자에 담습니다 (되돌릴 수 있음)." : "빈 폴더 {0}개를 휴지통으로 보냅니다 (되살릴 수 있음).", pick.Count), box ? "상자에 담기" : "휴지통으로", "취소")) return;
                int n = 0;
                Dialogs.Progress(this, "지우는 중", async (pr, ct) => await Task.Run(() =>
                {
                    // 그새 파일이 생긴 폴더는 건너뜀
                    var still = pick.Where(p => Directory.Exists(p) && !Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Any()).ToList();
                    if (box) { res = UndoBox.Put(still, I18n.T("빈 폴더"), UndoBox.Days, ct, pr); n = res.Done; return; }
                    Finder.Recycle(still);
                    n = still.Count(p => !Directory.Exists(p));
                }));
                if (res != null) BoxDone(res);
                _empty.RemoveAll(x => !Directory.Exists(x.path));
                Log(I18n.F("빈 폴더 {0}개 지움", n));
                Fill();
            };
            Fill();
            return page;
        }

        static DateTime LastUse(FEntry fe) { var w = fe.Write; return Kit.GetBool("unused.access", false) && fe.Access > w ? fe.Access : w; }
        Control BuildLarge() => FileListPage("large", "큰 파일", "공간을 많이 차지하는 파일을 큰 순서대로 보여 줍니다 (최대 1,000개). 두 번 누르면 위치를 엽니다.", false);
        Control BuildUnused() => FileListPage("unused", "안 쓰는 파일", "오랫동안 열거나 고치지 않은 파일과, 받은 파일 폴더에 남은 오래된 설치 파일을 찾습니다.", true);

        // ── 프로그램 ──
        Control BuildPrograms()
        {
            var t = T.Cur;
            var list = new TList();
            list.Col("이름", 260).Col("크기", 90, 1).Col("마지막 사용", 118).Col("설치한 날", 118).Col("게시자", 170).Col("버전", 120);
            var page = ListPage("프로그램", "설치된 프로그램의 크기와 마지막으로 쓴 때(Prefetch 기록)를 보여 줍니다. 오래 안 쓴 큰 프로그램부터 정리해 보세요.", list, out var tools, out var status);
            var re = Btn("새로 고침");
            var un = Btn("제거");
            var loc = Btn("설치 폴더 열기");
            tools.Controls.AddRange(new Control[] { re, un, loc });
            void Fill()
            {
                var rows = new List<TRow>();
                foreach (var p in _progs ?? new List<ProgramInfo>())
                {
                    string last = p.LastUsed.HasValue ? p.LastUsed.Value.ToString("yyyy-MM-dd") : "—";
                    bool old = p.LastUsed.HasValue && p.LastUsed.Value < DateTime.Now.AddDays(-180);
                    rows.Add(new TRow(p, p.Name, p.Size > 0 ? Kit.Size(p.Size) : "—", last, p.Installed?.ToString("yyyy-MM-dd") ?? "—", p.Publisher ?? "", p.Version ?? "") { Fore = old ? t.Warn : (Color?)null }
                        .K(p.Name, p.Size, p.LastUsed ?? DateTime.MinValue, p.Installed ?? DateTime.MinValue, p.Publisher ?? "", p.Version ?? ""));
                }
                list.SetRows(rows);
                status.Text = _progs == null ? I18n.T("불러오는 중…") : I18n.F("프로그램 {0}개 · 크기를 아는 것 합계 {1}", _progs.Count, Kit.Size(_progs.Sum(p => p.Size)));
            }
            async void Load()
            {
                re.Enabled = false; status.Text = I18n.T("불러오는 중…");
                var r = await Task.Run(() => Finder.Programs());
                if (list.IsDisposed) return;
                _progs = r; re.Enabled = true; Fill();
            }
            re.Click += (s, e) => Load();
            un.Click += async (s, e) =>
            {
                var p = list.SelectedRows.FirstOrDefault()?.Tag as ProgramInfo;
                if (p == null) { Dialogs.Info(this, "목록에서 지울 프로그램을 고르세요."); return; }
                if (string.IsNullOrEmpty(p.Uninstall)) { Dialogs.Error(this, "이 프로그램은 제거 명령이 등록되어 있지 않습니다."); return; }
                if (!Dialogs.Confirm(this, I18n.F("{0} 의 제거 프로그램을 실행합니다.", p.Name), "제거", "취소", true)) return;
                un.Enabled = false; status.Text = I18n.F("{0} 제거 중… (제거 창의 안내를 따르세요)", p.Name);
                await Task.Run(() => Finder.Uninstall(p));
                Log(I18n.F("프로그램 제거 실행: {0}", p.Name));
                if (!list.IsDisposed) { un.Enabled = true; Load(); }
            };
            loc.Click += (s, e) => { var p = list.SelectedRows.FirstOrDefault()?.Tag as ProgramInfo; if (p?.Dir != null && Directory.Exists(p.Dir)) Kit.Open(p.Dir); };
            list.RowActivated += r => { var p = (ProgramInfo)r.Tag; if (p.Dir != null && Directory.Exists(p.Dir)) Kit.Open(p.Dir); };
            if (_progs == null) Load(); else Fill();
            return page;
        }

        // ── 폴더 지도 ──
        // 폴더 크기 (TreeSize 처럼): 펼치는 나무 · 크기 막대 · 단위 · 보기 기준 · 최소 크기 · 찾기 · 스냅숏 비교 · 파일 종류 · 큰 파일 · CSV
        static readonly HashSet<string> _open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal static int _mapView; static int _mapMode, _mapUnit, _mapMin;
        static Dictionary<string, (long size, int files)> _cmp; static Snapshots.Info _cmpInfo;
        static readonly string[] MapModes = { "크기", "할당 크기", "파일 수", "비율 (%)", "변화 (비교)" };
        static readonly string[] MapUnits = { "단위 자동", "GB", "MB", "KB" };
        static readonly string[] MapMins = { "모든 폴더", "1 MB 이상", "100 MB 이상", "1 GB 이상", "10 GB 이상" };
        static readonly long[] MapMinBytes = { 0, 1L << 20, 100L << 20, 1L << 30, 10L << 30 };

        Control BuildMap()
        {
            var t = T.Cur;
            var tree = new TList { BarColumn = 5, Sortable = false };
            tree.Col("이름", 250).Col("크기", 84, 1).Col("할당 크기", 84, 1).Col("파일", 76, 1).Col("폴더", 60, 1).Col("상위 대비", 130).Col("변화", 0, 1).Col("마지막 변경", 130);
            var page = ListPage("폴더 크기", "폴더마다 차지하는 크기를 나무로 펼쳐 봅니다. ▸ 를 누르거나 두 번 누르면 펼치고, 훑을 때마다 남는 스냅숏으로 예전과 비교합니다.", tree, out var tools, out var status);
            var frame = tree.Parent;
            var types = new TList { BarColumn = 4, Dock = DockStyle.Fill, Visible = false };
            types.Col("파일 종류", 170).Col("크기", 110, 1).Col("할당 크기", 110, 1).Col("파일", 100, 1).Col("비율", 260);
            var top = new TList { Dock = DockStyle.Fill, Visible = false };
            top.Col("파일", 300).Col("크기", 110, 1).Col("수정한 날짜", 140).Col("폴더", 400);
            var grow = new TList { Dock = DockStyle.Fill, Visible = false };
            grow.Col("변화", 96, 1).Col("폴더", 370).Col("예전", 82, 1).Col("지금", 82, 1).Col("", 210);
            types.SetRowHeight(30); top.SetRowHeight(30); grow.SetRowHeight(30);
            frame.Controls.Add(types); frame.Controls.Add(top); frame.Controls.Add(grow);
            TravelView travel = null; string travelOf = null; bool canTravel = Labs.On("travel"); if (_mapView == 4 && !canTravel) _mapView = 0;

            var drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name).ToList();
            var drv = new TCombo(T.Dpi(110), drives.Select(d => (object)d.TrimEnd('\\')).Concat(new object[] { I18n.T("폴더…") }).ToArray());
            var up = Btn("위로");
            var rescan = Btn("다시 훑기");
            var reveal = Btn("탐색기에서 열기");
            var path = new Label { AutoSize = true, ForeColor = t.SubText, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(8), T.Dpi(9), 0, 0), Font = t.Font };
            var view = new TSegment(new[] { I18n.T("폴더 나무"), I18n.T("파일 종류"), I18n.T("큰 파일 200"), I18n.T("늘어난 곳") }.Concat(canTravel ? new[] { I18n.T("🧪 시간 여행") } : new string[0]).ToArray()) { SelectedIndex = _mapView };
            var mode = new TCombo(T.Dpi(130), MapModes.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = _mapMode };
            var unit = new TCombo(T.Dpi(110), MapUnits.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = _mapUnit };
            var min = new TCombo(T.Dpi(120), MapMins.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = _mapMin };
            var find = new TInput(T.Dpi(170)); find.Box.Text = "";
            Cue(find.Box, I18n.T("폴더 이름 찾기"));
            var cmp = new TCombo(T.Dpi(170), new object[] { I18n.T("비교 안 함") });
            var export = Btn("CSV 내보내기");
            tools.Controls.AddRange(new Control[] { drv, up, rescan, reveal, path });
            tools.SetFlowBreak(path, true);
            tools.Controls.AddRange(new Control[] { view, mode, unit, min, find, cmp, export });
            if (_mapDir == null) _mapDir = drives.FirstOrDefault() ?? "C:\\";

            DirTree shownTree = null;
            DirTree Tree(string dir) => _trees.Values.Where(tr => dir.StartsWith(tr.Root, StringComparison.OrdinalIgnoreCase) && tr.Get(dir) != null).OrderByDescending(tr => tr.Root.Length).FirstOrDefault();
            long Metric(DirTree.Node n) => _mapMode == 1 ? n.Alloc : _mapMode == 2 ? n.Files : _mapMode == 4 ? Delta(n) ?? 0 : n.Size;
            long? Delta(DirTree.Node n)
            {
                if (_cmp == null) return null;
                return _cmp.TryGetValue(n.Path, out var o) ? n.Size - o.size : n.Size;   // 예전에 없었거나 1 MB 미만이던 폴더는 지금 크기만큼 늘어난 것으로
            }
            string Sz(long v, long rootV)
            {
                if (_mapMode == 3) return (rootV <= 0 ? 0 : v * 100.0 / rootV).ToString("0.0") + " %";
                switch (_mapUnit)
                {
                    case 1: return (v / 1073741824.0).ToString("N2") + " GB";
                    case 2: return (v / 1048576.0).ToString("N1") + " MB";
                    case 3: return (v / 1024.0).ToString("N0") + " KB";
                    default: return Kit.Size(v);
                }
            }
            string Signed(long? d) => d == null ? "" : d == 0 ? "0" : (d > 0 ? "+" : "−") + Kit.Size(Math.Abs(d.Value));
            string When(DateTime d) => d == DateTime.MinValue ? "" : d.ToString("yyyy-MM-dd HH:mm");
            var depthOf = new Dictionary<DirTree.Node, int>();

            void ShowTree(DirTree tr, DirTree.Node rootN)
            {
                var rows = new List<TRow>(); depthOf.Clear();
                long rootSize = Math.Max(1, rootN.Size), rootAlloc = Math.Max(1, rootN.Alloc);
                long minB = MapMinBytes[Math.Max(0, Math.Min(4, _mapMin))];
                TRow Row(DirTree.Node n, int depth, string name, long parentM, bool hasKids, bool open)
                {
                    long m = Metric(n);
                    double frac = parentM == 0 ? 0 : Math.Max(0, Math.Min(1, Math.Abs(m) / (double)Math.Abs(parentM)));
                    string arrow = hasKids ? (open ? "▾ " : "▸ ") : "   ";
                    var r = new TRow(n, new string('\u2003', depth) + arrow + name, Sz(n.Size, rootSize), Sz(n.Alloc, rootAlloc), n.Files.ToString("N0"), n.Dirs.ToString("N0"),
                        (frac * 100).ToString(frac < 0.1 ? "0.0" : "0") + " %", Signed(Delta(n)), When(n.Latest)) { Bar = frac };
                    depthOf[n] = depth;
                    return r;
                }
                string q = find.Box.Text.Trim();
                if (q.Length > 0)
                {
                    // 찾기: 이 위치 아래에서 이름이 맞는 폴더를 크기 순으로 (최대 2000)
                    var hits = new List<DirTree.Node>();
                    void Walk(DirTree.Node n) { foreach (var k in n.Kids) { if (Path.GetFileName(k.Path).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 && k.Size >= minB) hits.Add(k); Walk(k); } }
                    Walk(rootN);
                    long mx = Math.Max(1, hits.Count > 0 ? hits.Max(Metric) : 1);
                    foreach (var k in hits.OrderByDescending(Metric).Take(2000))
                        rows.Add(Row(k, 0, k.Path.Substring(Math.Min(k.Path.Length, rootN.Path.TrimEnd('\\').Length)).TrimStart('\\'), Metric(rootN), false, false));
                    tree.SetRows(rows);
                    status.Text = I18n.F("'{0}' 이(가) 들어간 폴더 {1}개", q, hits.Count.ToString("N0"));
                    return;
                }
                void Add(DirTree.Node n, int depth, long parentM)
                {
                    bool open = depth == 0 || _open.Contains(n.Path);
                    var kids = n.Kids.Where(k => k.Size >= minB).ToList();
                    rows.Add(Row(n, depth, depth == 0 ? n.Path : Path.GetFileName(n.Path), parentM, n.Kids.Count > 0, open));
                    if (!open) return;
                    long m = Metric(n);
                    foreach (var k in kids.OrderByDescending(Metric)) Add(k, depth + 1, m);
                    if (n.OwnFiles > 0 && n.Kids.Count > 0 && _mapMode != 4)
                    {
                        long om = _mapMode == 1 ? n.OwnAlloc : _mapMode == 2 ? n.OwnFiles : n.Own;
                        double frac = m == 0 ? 0 : om / (double)m;
                        rows.Add(new TRow(null, new string('\u2003', depth + 1) + "   " + I18n.F("(이 폴더의 파일 {0}개)", n.OwnFiles.ToString("N0")), Sz(n.Own, rootSize), Sz(n.OwnAlloc, rootAlloc), n.OwnFiles.ToString("N0"), "",
                            (frac * 100).ToString(frac < 0.1 ? "0.0" : "0") + " %", "", "") { Bar = frac, Fore = t.SubText });
                    }
                }
                Add(rootN, 0, Metric(rootN));
                tree.SetRows(rows);
                status.Text = I18n.F("{0} · 할당 {1} · 파일 {2}개 · 폴더 {3}개 · {4} 에 훑음 · 클러스터 {5}", Kit.Size(rootN.Size), Kit.Size(rootN.Alloc), rootN.Files.ToString("N0"), rootN.Dirs.ToString("N0"),
                    tr.Scanned.ToString("MM-dd HH:mm"), Kit.Size(tr.Cluster)) + (_cmpInfo != null ? " · " + I18n.F("{0} 와 비교 ({1})", _cmpInfo.At.ToString("MM-dd HH:mm"), Signed(Delta(rootN))) : "");
            }
            void ShowTypes(DirTree tr)
            {
                long total = Math.Max(1, tr.Exts.Sum(x => x.Size));
                types.SetRows(tr.Exts.Select(x => new TRow(x, x.Name.Length == 0 ? I18n.T("(확장자 없음)") : x.Name, Kit.Size(x.Size), Kit.Size(x.Alloc), x.Count.ToString("N0"), Pct(x.Size, total)) { Bar = x.Size / (double)total }
                    .K(x.Name, x.Size, x.Alloc, x.Count, x.Size)));
                status.Text = I18n.F("{0} · 파일 종류 {1}가지", tr.Root, tr.Exts.Count.ToString("N0"));
            }
            void ShowTop(DirTree tr)
            {
                top.SetRows(tr.Top.Select(f => new TRow(f, Path.GetFileName(f.Path), Kit.Size(f.Size), When(f.Write), Path.GetDirectoryName(f.Path)).K(Path.GetFileName(f.Path), f.Size, f.Write, Path.GetDirectoryName(f.Path))));
                status.Text = I18n.F("{0} 에서 가장 큰 파일 {1}개", tr.Root, tr.Top.Count);
            }
            /* 기록이 둘 이상 있는 위치: 지금 폴더, 없으면 드라이브 */
            string SnapRoot() => new[] { _mapDir.Length > 3 ? _mapDir.TrimEnd('\\') : _mapDir, Path.GetPathRoot(_mapDir) }.FirstOrDefault(r => Snapshots.List(r).Count > 1) ?? _mapDir;
            void ShowGrow()
            {
                if (_demoWeek != null) { FillGrow(_demoWeek); return; }
                string root = _cmpInfo != null && shownTree != null ? shownTree.Root : SnapRoot(); var sl = Snapshots.List(root); var now = sl.FirstOrDefault(); var old = _cmpInfo ?? Snapshots.WeekBefore(sl, now);
                if (now == null || old == null || old.File == now.File) { grow.SetRows(new TRow[0]); status.Text = I18n.T(now == null ? "이 위치의 기록이 없습니다. '다시 훑기' 를 누르면 첫 기록이 남습니다." : "비교할 예전 기록이 없습니다. 하루 넘게 지난 뒤 다시 훑으면 늘어난 곳이 나옵니다."); return; }
                try { var r = Growth.Compare(root, Snapshots.Load(old), Snapshots.Load(now)); r.Old = old.At; r.New = now.At; FillGrow(r); } catch (Exception ex) { status.Text = ex.Message; }
            }
            void FillGrow(Growth.Report r)
            {
                grow.SetRows(r.Rows.Select(x => new TRow(x, Growth.Signed(x.Delta), x.Path, x.Was > 0 ? Kit.Size(x.Was) : "—", x.Now > 0 ? Kit.Size(x.Now) : "—", Mark(x).Trim().Trim('(', ')')) { Fore = x.Delta > 0 ? t.Warn : x.Delta < 0 ? t.Good : (Color?)null }.K(x.Delta, x.Path, x.Was, x.Now, "")));
                status.Text = I18n.F("{0} · {1} → {2} ({3}) · 전체 {4}", r.Root, r.Old.ToString("MM-dd HH:mm"), r.New.ToString("MM-dd HH:mm"), Growth.Span(r.Days), Growth.Signed(r.Now - r.Was)) + (r.Rest != 0 ? " · " + I18n.F("그 밖의 작은 변화 {0}", Growth.Signed(r.Rest)) : "") + (r.Rows.Count == 0 ? " · " + I18n.T("눈에 띄게 바뀐 폴더가 없습니다") : "");
            }
            void ShowTravel()
            {
                string root = SnapRoot(); if (travel != null && travelOf == root) { travel.Visible = true; return; }
                travel?.Dispose(); travel = null; var sl = Enumerable.Reverse(Snapshots.List(root)).ToList();
                if (sl.Count < 2) { status.Text = I18n.T("시간 여행에는 이 위치의 기록이 두 개 넘게 필요합니다. '다시 훑기' 를 누를 때마다 하나씩 남습니다."); return; }
                travelOf = root; travel = new TravelView(root, sl); travel.Status += m => status.Text = m; frame.Controls.Add(travel); travel.BringToFront();
            }
            void FillCmp(DirTree tr)
            {
                _syncing = true;
                cmp.Items.Clear(); cmp.Items.Add(I18n.T("비교 안 함"));
                var list = tr == null ? new List<Snapshots.Info>() : Snapshots.List(tr.Root).Where(i => Math.Abs((i.At - tr.Scanned).TotalSeconds) > 2).ToList();
                foreach (var i in list) cmp.Items.Add(i);
                int idx = _cmpInfo == null ? 0 : list.FindIndex(i => i.File == _cmpInfo.File) + 1;
                if (idx <= 0) { _cmp = null; _cmpInfo = null; idx = 0; }
                cmp.SelectedIndex = idx; cmp.Enabled = list.Count > 0;
                _syncing = false;
            }
            void Show()
            {
                var tr = Tree(_mapDir);
                path.Text = _mapDir;
                up.Enabled = Path.GetDirectoryName(_mapDir) != null;
                int di = drives.FindIndex(d => _mapDir.StartsWith(d, StringComparison.OrdinalIgnoreCase));
                if (di >= 0 && drv.SelectedIndex != di) { _syncing = true; drv.SelectedIndex = di; _syncing = false; }
                if (tr != shownTree) { shownTree = tr; FillCmp(tr); }
                tree.Visible = _mapView == 0; types.Visible = _mapView == 1; top.Visible = _mapView == 2; grow.Visible = _mapView == 3; if (travel != null) travel.Visible = _mapView == 4;
                int cw = _cmp == null ? 0 : T.Dpi(96); if (tree.Columns[6].Width != cw) tree.Columns[6].Width = cw;   // 변화: 비교할 때만
                mode.Visible = min.Visible = find.Visible = unit.Visible = export.Visible = _mapView == 0; cmp.Visible = _mapView == 0 || _mapView == 3;
                if (_mapView == 3) { ShowGrow(); return; }
                if (_mapView == 4) { ShowTravel(); return; }
                var n = tr?.Get(_mapDir);
                if (n == null) { tree.SetRows(new TRow[0]); types.SetRows(new TRow[0]); top.SetRows(new TRow[0]); status.Text = I18n.T("'다시 훑기' 를 누르면 이 위치의 폴더 크기를 계산합니다."); return; }
                if (_mapView == 1) ShowTypes(tr); else if (_mapView == 2) ShowTop(tr); else ShowTree(tr, n);
            }
            void Scan(string root)
            {
                DirTree res = null;
                if (Dialogs.Progress(this, "폴더 크기 계산", async (pr, ct) => res = await Task.Run(() => DirTree.Build(root, ct, (d, sz) => pr(-1, Kit.Size(sz) + "  ·  " + d)))))
                {
                    foreach (var k in _trees.Keys.Where(k => k.StartsWith(res.Root, StringComparison.OrdinalIgnoreCase)).ToList()) _trees.Remove(k);
                    _trees[res.Root] = res; _mapDir = res.Root; _cmp = null; _cmpInfo = null; shownTree = null; _home = null; travelOf = null;
                }
                Show();
            }
            void Toggle(DirTree.Node k, bool? to = null)
            {
                if (k == null || k.Kids.Count == 0 || !depthOf.TryGetValue(k, out int dep) || dep == 0) return;
                bool open = _open.Contains(k.Path);
                if (to == open) return;
                if (open) _open.Remove(k.Path); else _open.Add(k.Path);
                Show();
            }
            drv.SelectedIndexChanged += (s, e) =>
            {
                if (_syncing) return;
                if (drv.SelectedIndex == drives.Count)
                {
                    using (var fb = new FolderBrowserDialog()) if (fb.ShowDialog(this) == DialogResult.OK) { _mapDir = fb.SelectedPath; if (Tree(_mapDir) == null) Scan(_mapDir); else Show(); return; }
                    Show(); return;
                }
                _mapDir = drives[drv.SelectedIndex];
                if (Tree(_mapDir) == null) Scan(_mapDir); else Show();
            };
            up.Click += (s, e) => { var p = Path.GetDirectoryName(_mapDir); if (p != null) { _mapDir = p; if (Tree(_mapDir) == null) Scan(_mapDir); else Show(); } };
            rescan.Click += (s, e) => Scan(_mapDir);
            reveal.Click += (s, e) => Kit.Open(_mapDir);
            view.SelectedIndexChanged += (s, e) => { _mapView = view.SelectedIndex; Show(); };
            mode.SelectedIndexChanged += (s, e) =>
            {
                if (mode.SelectedIndex == 4 && _cmp == null) { Dialogs.Info(this, "먼저 '비교' 에서 예전 스냅숏을 고르세요."); mode.SelectedIndex = _mapMode; return; }
                _mapMode = mode.SelectedIndex; Show();
            };
            unit.SelectedIndexChanged += (s, e) => { _mapUnit = unit.SelectedIndex; Show(); };
            min.SelectedIndexChanged += (s, e) => { _mapMin = min.SelectedIndex; Show(); };
            var findTimer = new System.Windows.Forms.Timer { Interval = 250 };
            findTimer.Tick += (s, e) => { findTimer.Stop(); Show(); };
            find.Box.TextChanged += (s, e) => { findTimer.Stop(); findTimer.Start(); };
            page.Disposed += (s, e) => findTimer.Dispose();
            cmp.SelectedIndexChanged += (s, e) =>
            {
                if (_syncing) return;
                var info = cmp.SelectedItem as Snapshots.Info;
                if (info == null) { _cmp = null; _cmpInfo = null; if (_mapMode == 4) { _mapMode = 0; mode.SelectedIndex = 0; } Show(); return; }
                Dictionary<string, (long, int)> d = null;
                try { d = Snapshots.Load(info); } catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                _cmp = d; _cmpInfo = d != null ? info : null;
                Show();
            };
            export.Click += (s, e) =>
            {
                var tr = Tree(_mapDir); var n = tr?.Get(_mapDir); if (n == null) return;
                using (var sf = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "SpaceUp-" + (Path.GetFileName(_mapDir.TrimEnd('\\')) is string fn && fn.Length > 0 ? fn : _mapDir.Substring(0, 1)) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" })
                {
                    if (sf.ShowDialog(this) != DialogResult.OK) return;
                    var sb = new System.Text.StringBuilder("\"Path\",\"Size\",\"Allocated\",\"Files\",\"Folders\",\"% of parent\",\"Change\",\"Last change\"\r\n");
                    foreach (var r in tree.Rows)
                    {
                        if (!(r.Tag is DirTree.Node k)) continue;
                        long pm = k.Parent != null ? Math.Max(1, Metric(k.Parent)) : Math.Max(1, Metric(k));
                        sb.Append('"').Append(k.Path.Replace("\"", "\"\"")).Append("\",").Append(k.Size).Append(',').Append(k.Alloc).Append(',').Append(k.Files).Append(',').Append(k.Dirs).Append(',')
                          .Append((Metric(k) * 100.0 / pm).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(Delta(k)?.ToString() ?? "").Append(',').Append(When(k.Latest)).Append("\r\n");
                    }
                    try { File.WriteAllText(sf.FileName, sb.ToString(), new System.Text.UTF8Encoding(true)); Kit.Open(Path.GetDirectoryName(sf.FileName)); }
                    catch (Exception ex) { Dialogs.Error(this, ex.Message); }
                }
            };
            tree.RowActivated += r => { if (r.Tag is DirTree.Node k) { if (k.Kids.Count > 0 && depthOf.TryGetValue(k, out int dp) && dp > 0) Toggle(k); else if (find.Box.Text.Length > 0) { find.Box.Text = ""; _mapDir = k.Path; Show(); } } };
            tree.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var hit = tree.HitTest(e.Location);
                if (hit.Item == null || !(tree.Rows[hit.Item.Index].Tag is DirTree.Node k) || !depthOf.TryGetValue(k, out int dp) || dp == 0) return;
                // 그릴 때와 똑같이 잼: 테마 글꼴 · TextRenderer 기본 왼쪽 여백 · 깊이만큼의 전각 공백
                var f = T.Cur.Font; var np = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                int pad = (TextRenderer.MeasureText("x", f).Width - TextRenderer.MeasureText("x", f, Size.Empty, np).Width) / 2;
                int ind = dp == 0 ? 0 : TextRenderer.MeasureText(new string(' ', dp), f, Size.Empty, np).Width;
                int ax = hit.Item.Bounds.Left + T.Dpi(8) + pad + ind, aw = TextRenderer.MeasureText("▸", f, Size.Empty, np).Width;
                if (e.X >= ax - T.Dpi(6) && e.X <= ax + aw + T.Dpi(6)) Toggle(k);
            };
            tree.KeyDown += (s, e) =>
            {
                if (tree.SelectedIndices.Count == 0 || !(tree.Rows[tree.SelectedIndices[0]].Tag is DirTree.Node k)) return;
                if (e.KeyCode == Keys.Right) { Toggle(k, true); e.Handled = true; }
                else if (e.KeyCode == Keys.Left) { if (_open.Contains(k.Path)) Toggle(k, false); else if (k.Parent != null) { int i = tree.Rows.ToList().FindIndex(r => r.Tag == k.Parent); if (i >= 0) { tree.SelectedIndices.Clear(); tree.SelectedIndices.Add(i); tree.EnsureVisible(i); } } e.Handled = true; }
            };
            tree.RowMenu = r =>
            {
                if (!(r.Tag is DirTree.Node k)) return null;
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                if (k.Kids.Count > 0) m.Items.Add(I18n.T(_open.Contains(k.Path) ? "접기" : "펼치기"), null, (s, e) => Toggle(k));
                m.Items.Add(I18n.T("이 폴더를 맨 위로"), null, (s, e) => { find.Box.Text = ""; _mapDir = k.Path; Show(); });
                m.Items.Add(I18n.T("탐색기에서 열기"), null, (s, e) => Kit.Open(k.Path));
                m.Items.Add(I18n.T("이 폴더에서 큰 파일 찾기"), null, (s, e) => { _customRoot = k.Path; _rangeSel = -2; ShowPage("large"); });
                if (k.Parent != null && !Finder.Exclusions.Any(x => x.Equals(k.Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                    m.Items.Add(I18n.T("검사에서 제외"), null, (s, e) => { Finder.SetExclusions(Finder.Exclusions.Concat(new[] { k.Path })); Dialogs.Info(this, I18n.F("{0}\n이 폴더는 이제 큰 파일 · 안 쓰는 파일 · 중복 · 빈 폴더 검사에서 빠집니다. (설정 › 제외할 폴더)", k.Path)); });
                m.Items.Add(I18n.T("이 폴더 지켜보기 (한도 · 까닭)…"), null, (s, e) => EditGuard(k.Path));
                if (Labs.On("compress"))
                {
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(I18n.T("🧪 이 폴더 압축 (NTFS)…"), null, (s, e) => CompressDir(k.Path, false));
                    m.Items.Add(I18n.T("🧪 압축 풀기"), null, (s, e) => CompressDir(k.Path, true));
                }
                return m;
            };
            grow.RowActivated += r => { if (r.Tag is Growth.Row x && Directory.Exists(x.Path)) Kit.Open(x.Path); };
            grow.RowMenu = r =>
            {
                if (!(r.Tag is Growth.Row x) || !Directory.Exists(x.Path)) return null;
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                m.Items.Add(I18n.T("탐색기에서 열기"), null, (s, e) => Kit.Open(x.Path));
                m.Items.Add(I18n.T("이 폴더에서 큰 파일 찾기"), null, (s, e) => { _customRoot = x.Path; _rangeSel = -2; ShowPage("large"); });
                m.Items.Add(I18n.T("이 폴더 지켜보기 (한도 · 까닭)…"), null, (s, e) => EditGuard(x.Path));
                return m;
            };
            top.RowActivated += r => { if (r.Tag is FEntry f) Select(f.Path); };
            top.RowMenu = r =>
            {
                if (!(r.Tag is FEntry f)) return null;
                var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
                m.Items.Add(I18n.T("탐색기에서 보기"), null, (s, e) => Select(f.Path));
                return m;
            };
            Show();
            return page;
        }
        // 🧪 실험실 › 폴더 NTFS 압축
        void CompressDir(string dir, bool undo)
        {
            var why = Labs.CompressBlocked(dir);
            if (why != null) { Dialogs.Error(this, why); return; }
            bool lzx = false;
            if (!undo)
            {
                int ch = Dialogs.Choose(this, dir + "\n\n" + I18n.T("폴더 안 파일을 NTFS 압축합니다. 파일은 그대로 쓸 수 있지만, 열 때 CPU 를 조금 더 씁니다.") + "\n\n" +
                    I18n.T("· 보통: 모든 파일에 맞고, 파일을 고쳐도 압축이 유지됩니다.\n· 강하게 (LZX): 게임 · 프로그램처럼 잘 바뀌지 않는 파일을 더 작게 합니다. 고친 파일은 압축이 풀립니다.\n· 이미 압축된 파일(동영상 · 사진 · zip)은 거의 줄지 않습니다."), "보통", "강하게 (LZX)", "취소");
                if (ch != 0 && ch != 1) return;
                lzx = ch == 1;
            }
            else if (!Dialogs.Confirm(this, dir + "\n\n" + I18n.T("폴더 안 파일의 압축을 풉니다. 디스크를 더 차지하게 됩니다."), "압축 풀기")) return;
            (long before, long after, int code) r = (0, 0, 0);
            if (!Dialogs.Progress(this, undo ? "압축 푸는 중" : "압축하는 중", async (pr, ct) => { pr(-1, "compact.exe 실행 중… (창을 닫지 마세요)"); r = await Task.Run(() => Labs.Compress(dir, lzx, undo, ct)); }, false)) return;
            long saved = Math.Max(0, r.before - r.after);
            if (undo) Log(I18n.F("압축 풀기 · {0}", dir));
            else Log(I18n.F("폴더 압축 ({0}) · {1} 줄임 · {2}", lzx ? "LZX" : "NTFS", Kit.Size(saved), dir), saved);
            Dialogs.Info(this, I18n.F("디스크에서 차지하는 크기: {0} → {1}", Kit.Size(r.before), Kit.Size(r.after)) + (r.code != 0 ? "\n" + I18n.F("compact.exe 가 일부 파일을 처리하지 못했습니다 (코드 {0}). 사용 중인 파일일 수 있습니다.", r.code) : "") + "\n" + I18n.T("'다시 훑기' 를 누르면 할당 크기가 새로 보입니다."));
        }

        static bool _syncing; static Growth.Report _demoWeek;
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        /// <summary>입력칸 안내 글자 (EM_SETCUEBANNER)</summary>
        static void Cue(TextBox b, string text) { if (b.IsHandleCreated) SendMessage(b.Handle, 0x1501, (IntPtr)1, text); else b.HandleCreated += (s, e) => SendMessage(b.Handle, 0x1501, (IntPtr)1, text); }
        static void Select(string path) { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } }
        static string Pct(long v, long total) => (v * 100.0 / total).ToString(v * 100.0 / total < 10 ? "0.0" : "0") + "%";

        // ── 설정 ──
        void BuildMoreSettings(FlowLayoutPanel f)
        {
            var fr = new TCard("처음 설정", "처음 켰을 때 나온 설정 마법사 (모양 · 업데이트 · 정리 방식 · 제외할 폴더 · 실험실)");
            var again = Btn("처음 설정 다시");
            again.Click += (s, e) => FirstRun.Run(this);
            Full(fr, L.Row(again, L.Text(I18n.T("건너뛰거나 닫아도 지금 설정은 그대로입니다."), true)));
            f.Controls.Add(fr);

            DeleteCard(f);
            var u = new TCard("안 쓰는 파일", "'마지막 사용' 을 판단하는 기준");
            var acc = new TCheck("마지막으로 연 시간(접근 시간)도 따지기") { Checked = Kit.GetBool("unused.access", false) };
            acc.CheckedChanged += (s, e) => Kit.Set("unused.access", acc.Checked);
            Full(u, acc);
            Full(u, Sub("기본은 마지막으로 고친 때만 봅니다. 백신 · 검색 색인이 파일을 읽을 때도 접근 시간이 바뀌어서, 켜면 거의 모든 파일이 최근에 쓴 것으로 보일 수 있습니다."));
            if (Labs.On("lastaccess")) Full(u, L.Color_(I18n.T("🧪 실험실에서 NTFS 마지막 접근 시간 기록을 껐기 때문에 접근 시간은 더 이상 새로 기록되지 않습니다."), T.Cur.Warn));
            f.Controls.Add(u);

            // 제외할 폴더
            var ex = new TCard("제외할 폴더", "큰 파일 · 안 쓰는 파일 · 중복 · 빈 폴더 검사에서 빼고, 지우거나 옮기지도 않는 폴더");
            var cur = Finder.Exclusions;
            if (cur.Length == 0) Full(ex, Sub("아직 없습니다. 백업 · 작업 폴더처럼 건드리면 안 되는 곳을 더해 두세요."));
            foreach (var d in cur)
            {
                string dd = d;
                var rm = Btn("빼기");
                rm.Click += (s, e) => { Finder.SetExclusions(Finder.Exclusions.Where(x => !x.Equals(dd, StringComparison.OrdinalIgnoreCase))); RefreshPage(); };
                Full(ex, L.Row(rm, L.Text(d)));
            }
            var add = Btn("폴더 더하기…");
            add.Click += (s, e) =>
            {
                using (var fb = new FolderBrowserDialog { Description = I18n.T("검사에서 뺄 폴더를 고르세요") })
                    if (fb.ShowDialog(this) == DialogResult.OK) { Finder.SetExclusions(Finder.Exclusions.Concat(new[] { fb.SelectedPath })); RefreshPage(); }
            };
            Full(ex, add);
            f.Controls.Add(ex);

            // 정리 기록
            var h = History();
            var hc = new TCard("정리 기록", h.Count == 0 ? I18n.T("아직 정리한 기록이 없습니다.") : I18n.F("{0}번 정리 · 지금까지 확보한 공간 {1}", h.Count, Kit.Size(h.Sum(x => x.bytes))));
            foreach (var x in Enumerable.Reverse(h).Take(8)) Full(hc, Sub(x.when + "    " + x.what));
            if (h.Count > 0)
            {
                var openH = Btn("기록 전체 보기"); openH.Click += (s, e) => Kit.Open(HistPath);
                var clr = Btn("기록 지우기");
                clr.Click += (s, e) => { if (Dialogs.Confirm(this, "정리 기록을 지웁니다. 지운 파일은 그대로이고, 기록만 없어집니다.", "지우기", "취소", true)) { try { File.Delete(HistPath); } catch { } RefreshPage(); } };
                Full(hc, L.Row(openH, clr));
            }
            f.Controls.Add(hc);

            // 🧪 실험실
            var t = T.Cur;
            var lab = new TCard("실험실", "Labs");
            Full(lab, L.Color_(I18n.T("실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요."), t.Warn, true));
            foreach (var (id, name, desc, risky) in LabItems)
            {
                var cb = new TCheck("🧪 " + I18n.T(name)) { Checked = Labs.On(id) };
                string rk = risky;
                cb.CheckedChanged += (s, e) =>
                {
                    if (cb.Checked && rk != null && !Labs.On(id) && !Dialogs.Confirm(this, rk, "켜기", "취소", true)) { cb.Checked = false; return; }
                    Kit.Set("lab." + id, cb.Checked);
                };
                Full(lab, cb);
                Full(lab, Sub(desc));
            }

            // 🧪 시스템 튜닝: Windows 값을 바꿈 — 켤 때 경고 · 원래 값 백업 · 끄면 정확히 되돌림
            Full(lab, L.Color_(I18n.T("시스템 튜닝 — Windows 저장소 설정을 바꿉니다. 켤 때 원래 값을 저장해 두고, 끄면 정확히 그대로 되돌립니다."), t.Warn, true));
            foreach (var x in Labs.SysLabs)
            {
                var sx = x;
                var cb = new TCheck("🧪 " + I18n.T(x.Name) + "  " + I18n.T("(시스템)")) { Checked = Labs.On(x.Id) };
                bool busy = false;
                cb.CheckedChanged += (s, e) =>
                {
                    if (busy || cb.Checked == Labs.On(sx.Id)) return;
                    busy = true;
                    try
                    {
                        if (cb.Checked) { if (!SysLabOn(sx)) cb.Checked = false; }
                        else if (!SysLabOff(sx)) cb.Checked = true;
                    }
                    finally { busy = false; }
                    BeginInvoke(new Action(RefreshPage));
                };
                Full(lab, cb);
                Full(lab, Sub(x.Desc));
                Full(lab, Sub(I18n.T("지금: ") + Labs.Now(x) + (x.Reboot ? "  ·  " + I18n.T("다시 시작해야 적용") : "") + (x.Machine ? "  ·  " + I18n.T("관리자 권한 필요") : "")));
            }
            var all = Btn("모두 되돌리기");
            all.Enabled = Labs.AnyBackup || LabItems.Any(x => Labs.On(x.id));
            all.Click += (s, e) =>
            {
                if (!Dialogs.Confirm(this, "실험실이 바꾼 Windows 값을 모두 원래대로 되돌리고, 실험 기능을 모두 끕니다.", "모두 되돌리기", "취소")) return;
                var fail = Labs.RevertAll(out bool needAdmin);
                foreach (var x in LabItems) Kit.Set("lab." + x.id, false);
                if (needAdmin) fail.Add(I18n.T("관리자 권한이 필요합니다."));
                if (fail.Count > 0) Dialogs.Error(this, I18n.T("일부 값을 되돌리지 못했습니다:") + "\n" + string.Join("\n", fail));
                else Dialogs.Info(this, Labs.SysLabs.Any(x => x.Reboot) ? "모두 되돌렸습니다. 일부는 다시 시작해야 적용됩니다." : "모두 되돌렸습니다.");
                RefreshPage();
            };
            Full(lab, L.Row(all, L.Text(I18n.T("앱을 제거할 때도 자동으로 되돌립니다. 명령 줄: spaceup labs revert"), true)));
            f.Controls.Add(lab);
        }

        /// <summary>시스템 튜닝 켜기: 바꿀 값 · 문제 · 되돌리는 법을 보여 주고 '이해했고 켭니다' 를 눌러야 적용</summary>
        bool SysLabOn(Labs.SysLab x) => SysLabConfirm(this, x) && SysLabApply(this, x);

        /// <summary>시스템 튜닝 켜기 전 확인 (원래의 경고 창). 처음 설정 마법사도 이 창을 그대로 거침</summary>
        internal static bool SysLabConfirm(IWin32Window owner, Labs.SysLab x)
        {
            string why = x.Blocked?.Invoke();
            if (why != null) { Dialogs.Error(owner, why); return false; }
            if (x.Machine && !Kit.IsAdmin && Labs.TestRoot == null) { Dialogs.Error(owner, "관리자 권한이 필요합니다."); return false; }
            string vals = string.Join("\n", x.Vals.Select(v => { var r = Labs.Read(v); return "  " + v.Path + ":  " + (r.exists ? Labs.Hex(r.value) : I18n.T("없음")) + " → " + Labs.Hex(v.Value); }));
            string text = "🧪 " + I18n.T(x.Name) + "\n\n"
                + I18n.T("바꾸는 값:") + "\n" + vals + "\n\n"
                + I18n.T("생길 수 있는 문제:") + "\n" + I18n.T(x.Risk) + "\n\n"
                + I18n.T("되돌리는 법: 이 칸을 끄거나 설정 › 실험실 › 모두 되돌리기 (명령 줄: spaceup labs revert). 바꾸기 전 값을 저장해 두었다가 정확히 그대로 되돌립니다.")
                + (x.Reboot ? "\n\n" + I18n.T("다시 시작해야 적용됩니다.") : "");
            return Dialogs.Confirm(owner, text, "이해했고 켭니다", "취소", true, "시스템 설정 바꾸기");
        }

        internal static bool SysLabApply(IWin32Window owner, Labs.SysLab x, bool quiet = false)
        {
            try { Labs.Apply(x); }
            catch (Exception ex) { Dialogs.Error(owner, I18n.T("바꾸지 못했고, 원래 값으로 되돌렸습니다:") + "\n" + ex.Message); return false; }
            Log(I18n.F("실험실: {0} 켬", I18n.T(x.Name)));
            if (x.Reboot && !quiet) Dialogs.Info(owner, "적용했습니다. 다시 시작하면 효과가 납니다.");
            return true;
        }

        bool SysLabOff(Labs.SysLab x) => SysLabOff(this, x);
        internal static bool SysLabOff(IWin32Window owner, Labs.SysLab x, bool quiet = false)
        {
            if (x.Machine && !Kit.IsAdmin && Labs.TestRoot == null) { Dialogs.Error(owner, "관리자 권한이 필요합니다."); return false; }
            var fail = Labs.Revert(x);
            if (fail.Count > 0) { Dialogs.Error(owner, I18n.T("일부 값을 되돌리지 못했습니다:") + "\n" + string.Join("\n", fail)); return false; }
            Log(I18n.F("실험실: {0} 끔 (원래 값으로 되돌림)", I18n.T(x.Name)));
            if (x.Reboot && !quiet) Dialogs.Info(owner, "원래 값으로 되돌렸습니다. 다시 시작하면 완전히 돌아갑니다.");
            return true;
        }

        internal static readonly (string id, string name, string desc, string risky)[] LabItems =
        {
            ("forecast", "언제 꽉 차나", "한눈에 페이지의 드라이브마다 언제쯤 가득 찰지 폭으로 짐작합니다. SpaceUp 을 연 날의 남은 공간만으로 셈하므로, 큰 파일을 한꺼번에 받으면 틀립니다.", null),
            ("travel", "빈 공간 지도 시간 여행", "폴더 크기 페이지에 '시간 여행' 이 생깁니다. 훑을 때마다 남은 기록을 넘기며 무엇이 빈 공간을 밀어냈는지 네모 지도로 봅니다. 기록이 없는 날은 볼 수 없습니다.", null),
            ("compress", "폴더 NTFS 압축", "폴더 크기 페이지의 오른쪽 클릭 메뉴에 '이 폴더 압축' 이 생깁니다. 파일을 지우지 않고 디스크 공간만 줄입니다.",
                "폴더 압축은 파일을 디스크에 다시 씁니다. 큰 폴더는 오래 걸리고, 압축한 파일은 열 때 CPU 를 조금 더 씁니다.\n켤까요?"),
            ("sysfiles", "시스템 큰 파일", "한눈에 페이지에 최대 절전 · 페이지 · 스왑 파일과 복원 지점 크기를 보여 주고, 최대 절전을 끄고 켤 수 있습니다.",
                "이 기능은 Windows 설정(최대 절전)을 바꿀 수 있습니다. 바꾸기 전에 한 번 더 묻습니다.\n켤까요?"),
            ("autoscan", "열 때 정크 미리 검사", "앱을 열면 뒤에서 정크를 검사해 두어, 한눈에 페이지에 정리할 수 있는 크기가 바로 보입니다.", null),
            ("diskhealth", "디스크 상태", "한눈에 페이지에 디스크마다 SSD/HDD · 건강 · 온도 · 수명 사용량 · 켜진 시간을 보여 줍니다 (읽기만 함).", null),
        };

        // DevShot 용: 예시 결과 채우기
        public static void DemoData()
        {
            _junkScanned = true;
            var rnd = new Random(7);
            foreach (var c in _junk = Junk.All()) { c.Size = (long)(rnd.NextDouble() * 900 * (1 << 20)); c.Count = rnd.Next(3, 4000); }
            _junk.First(c => c.Id == "wintemp").Note = "관리자 권한이 없어 일부만 검사";
            string home = @"C:\Users\minji";   // 화면용 가짜 이름 (실제 사용자 이름이 찍히지 않게)
            FEntry F(string p, long mb, int daysAgo) => new FEntry { Path = Path.Combine(home, p), Size = mb << 20, Write = DateTime.Now.AddDays(-daysAgo), Access = DateTime.Now.AddDays(-daysAgo), Create = DateTime.Now.AddDays(-daysAgo - 3) };
            _large = new List<FEntry> { F(@"Videos\여행 2025.mp4", 8200, 300), F(@"Downloads\ubuntu-24.04-desktop-amd64.iso", 6100, 410), F(@"Documents\Backups\phone-backup.zip", 4300, 90), F(@"Videos\OBS\녹화 2026-10-02.mkv", 2900, 60), F(@"Downloads\Setup\VisualStudioSetup.exe", 1900, 700), F(@"Pictures\RAW\IMG_0412.CR3", 64, 20) };
            _unused = _large.Where(x => x.Write < DateTime.Now.AddDays(-365)).ToList();
            _empty = new List<(string, int, DateTime)>
            {
                (Path.Combine(home, @"Documents\새 폴더"), 0, DateTime.Now.AddDays(-210)), (Path.Combine(home, @"Documents\프로젝트\old-build"), 6, DateTime.Now.AddDays(-480)),
                (Path.Combine(home, @"Downloads\압축 풀기"), 2, DateTime.Now.AddDays(-35)), (Path.Combine(home, @"Pictures\Screenshots 2024"), 0, DateTime.Now.AddDays(-620)),
                (Path.Combine(home, @"Videos\Captures"), 0, DateTime.Now.AddDays(-90)),
            };
            _dupes = new List<DupGroup>
            {
                new DupGroup { Size = 512L << 20, Files = { F(@"Videos\clip.mp4", 512, 100), F(@"Downloads\clip (1).mp4", 512, 40) } },
                new DupGroup { Size = 34L << 20, Files = { F(@"Documents\보고서.pdf", 34, 200), F(@"Desktop\보고서.pdf", 34, 199), F(@"Downloads\보고서 (2).pdf", 34, 30) } },
            };
            _progs = new List<ProgramInfo>
            {
                new ProgramInfo { Name = "Steam", Publisher = "Valve Corporation", Version = "2.10.91.91", Size = 1200L << 20, LastUsed = DateTime.Now.AddDays(-2), Installed = DateTime.Now.AddDays(-400) },
                new ProgramInfo { Name = "Adobe Photoshop 2025", Publisher = "Adobe Inc.", Version = "26.0", Size = 4800L << 20, LastUsed = DateTime.Now.AddDays(-260), Installed = DateTime.Now.AddDays(-500) },
                new ProgramInfo { Name = "Visual Studio Code", Publisher = "Microsoft Corporation", Version = "1.105.0", Size = 420L << 20, LastUsed = DateTime.Now.AddDays(-1), Installed = DateTime.Now.AddDays(-300) },
            };
            // 폴더 크기 (나무): 몇 단계 펼친 모습이 보이게
            var tr = new DirTree("C:\\") { Cluster = 4096 };
            var rnd7 = new Random(7);
            DirTree.Node Mk(DirTree.Node par, string name, double gb, int files)
            {
                var k = new DirTree.Node { Path = par == null ? name : (par.Path.EndsWith("\\") ? par.Path : par.Path + "\\") + name, Parent = par, Scanned = DateTime.Now,
                    Own = (long)(gb * (1L << 30)), OwnFiles = files, Latest = DateTime.Now.AddHours(-rnd7.Next(1, 900)) };
                k.OwnAlloc = k.Own + files * 2048L; tr.Map[k.Path] = k; par?.Kids.Add(k);
                return k;
            }
            var root = Mk(null, "C:\\", 0.02, 4);
            var users = Mk(root, "Users", 0, 2); var me = Mk(users, "Studio", 0.3, 40);
            Mk(Mk(me, "Videos", 2.1, 120), "Captures", 54.6, 812); Mk(me, "Downloads", 18.4, 2310); Mk(me, "Documents", 6.2, 15400); Mk(me, "Pictures", 22.8, 31200);
            var appd = Mk(me, "AppData", 1.1, 900); Mk(appd, "Local", 19.7, 182000); Mk(appd, "Roaming", 4.3, 41000);
            Mk(users, "Public", 0.4, 120);
            var pf = Mk(root, "Program Files", 0.1, 10); Mk(pf, "Steam", 162.4, 48300); Mk(pf, "Adobe", 9.8, 21000); Mk(pf, "Microsoft Office", 4.1, 12000);
            Mk(root, "Program Files (x86)", 12.1, 37000); Mk(root, "ProgramData", 6.4, 52000);
            var win = Mk(root, "Windows", 3.2, 2100); Mk(win, "WinSxS", 11.9, 98000); Mk(win, "System32", 7.6, 21000); Mk(win, "SoftwareDistribution", 3.4, 1300);
            Mk(root, "$Recycle.Bin", 1.2, 64);
            foreach (var n in tr.Map.Values.OrderByDescending(n => n.Path.Length).ToList())
            {
                n.Size += n.Own; n.Alloc += n.OwnAlloc; n.Files += n.OwnFiles;
                if (n.Parent != null) { n.Parent.Size += n.Size; n.Parent.Alloc += n.Alloc; n.Parent.Files += n.Files; n.Parent.Dirs += n.Dirs + 1; if (n.Latest > n.Parent.Latest) n.Parent.Latest = n.Latest; }
            }
            tr.Exts = new List<DirTree.Ext>();
            foreach (var (x, gb, c) in new[] { (".mp4", 61.2, 930), (".pak", 88.4, 410), (".dll", 24.7, 61000), (".jpg", 18.9, 29800), (".exe", 9.6, 3100), (".vhdx", 12.0, 2), (".png", 6.1, 22000), ("", 4.4, 9000), (".zip", 7.7, 140), (".mkv", 3.3, 12) })
                tr.Exts.Add(new DirTree.Ext { Name = x, Size = (long)(gb * (1L << 30)), Alloc = (long)(gb * (1L << 30)) + c * 2048L, Count = c });
            tr.Exts = tr.Exts.OrderByDescending(x => x.Size).ToList();
            tr.Top = new List<FEntry>
            {
                new FEntry { Path = @"C:\Program Files\Steam\steamapps\common\Space Game\Data\world.pak", Size = 38L << 30, Write = DateTime.Now.AddDays(-3) },
                new FEntry { Path = @"C:\Users\Studio\Videos\Captures\2026-11-30 raid.mp4", Size = 9L << 30, Write = DateTime.Now.AddDays(-9) },
                new FEntry { Path = @"C:\Users\Studio\Downloads\ubuntu-26.04-desktop-amd64.iso", Size = 6L << 30, Write = DateTime.Now.AddDays(-40) },
                new FEntry { Path = @"C:\Users\Studio\AppData\Local\Docker\wsl\disk\docker_data.vhdx", Size = 12L << 30, Write = DateTime.Now.AddHours(-5) },
            }.OrderByDescending(f => f.Size).ToList();
            _trees[tr.Root] = tr; _mapDir = "C:\\";
            _open.Clear(); _open.Add(users.Path); _open.Add(me.Path); _open.Add(pf.Path);
            DemoMore();
        }
    }
}
