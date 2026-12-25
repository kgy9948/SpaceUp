// 1.9.0: 지우는 방법 고르기 · 되돌림 상자 · 미리 열기 · 지난주와 비교 · 폴더 지킴이 · 하루 한 번 조용히 기록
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
    public sealed partial class MainForm
    {
        // ── 지우는 방법: box 되돌림 상자 · recycle 휴지통 · direct 바로 삭제 ──
        /// <summary>1.8.0 까지의 설정(delete.recycle)도 그대로 읽음</summary>
        internal static string How
        {
            get { var h = Kit.Get("delete.how", ""); if (h == "box" || h == "recycle" || h == "direct") return h; return Kit.GetBool("delete.recycle", true) ? "recycle" : "direct"; }
            set => Kit.Set("delete.how", value);
        }
        internal static readonly string[] Hows = { "box", "recycle", "direct" };
        internal static readonly string[] HowNames = { "되돌림 상자에 담기", "휴지통으로 보내기", "바로 삭제 (되살릴 수 없음)" };
        static string Day(DateTime d) => I18n.En ? d.ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture) : d.Month + "월 " + d.Day + "일";
        internal static string BoxText(int days) => I18n.F("{0}까지는 원래 자리 · 시간 그대로 되돌릴 수 있습니다. 그동안 빈 공간은 늘지 않고, 기한이 지나면 비울지 묻습니다.", Day(DateTime.Now.AddDays(days)));

        /// <summary>지우기 전 확인: 방법 고르기 + 미리 보기. 그만두면 null. files 는 미리 보며 뺀 것을 뺀 목록이 됨</summary>
        string AskHow(ref List<FEntry> files)
        {
            string how = How;
            for (; ; )
            {
                var l = files; var opt = new TCheck[3]; string grp = "how" + Environment.TickCount;
                int r = Dialogs.Custom(this, "지우기 전에", I18n.F("파일 {0}개 · {1}", l.Count, Kit.Size(l.Sum(f => f.Size))), new[] { "이대로 지우기", "미리 열기", "취소" }, b =>
                {
                    foreach (var f in l.Take(4)) b.Body.Controls.Add(new RawLine("· " + Path.GetFileName(f.Path) + "   " + Kit.Size(f.Size), T.Cur.Font, T.Cur.SubText, T.Dpi(500)) { Margin = new Padding(0, 0, 0, T.Dpi(2)) });
                    if (l.Count > 4) b.Body.Controls.Add(L.Text(I18n.F("… 외 {0}개", l.Count - 4), true));
                    for (int i = 0; i < 3; i++)
                    {
                        string h = Hows[i]; opt[i] = new TCheck(HowNames[i], true, grp) { Checked = h == how, Margin = new Padding(0, T.Dpi(8), 0, 0) };
                        opt[i].CheckedChanged += (s, e) => { if (((TCheck)s).Checked) how = h; };
                        b.Body.Controls.Add(opt[i]);
                        var sub = L.Text(i == 0 ? BoxText(UndoBox.Days) : I18n.T(i == 1 ? "Windows 휴지통에서 되살립니다. 휴지통보다 큰 파일은 Windows 가 바로 지울지 먼저 묻습니다." : "바로 빈 공간이 되지만 다시 살릴 수 없습니다."), true, 470); sub.Margin = Padding.Empty; var sp = L.Stack(sub); sp.Margin = new Padding(T.Dpi(26), 0, 0, 0); b.Body.Controls.Add(sp);
                    }
                }, 580);
                if (r == 1)
                {
                    var en = l.Select(f => new PeekForm.Entry { Name = f.Path, Real = f.Path, Info = Kit.Size(f.Size) + " · " + f.Write.ToString("yyyy-MM-dd"), Tag = f }).ToList();
                    using (var pf = new PeekForm(en, 0, true)) pf.ShowDialog(this);
                    files = en.Where(x => !x.Keep).Select(x => (FEntry)x.Tag).ToList();
                    if (files.Count == 0) return null;
                    continue;
                }
                if (r != 0) return null;
                if (how == "direct" && !Dialogs.Confirm(this, I18n.F("파일 {0}개 ({1}) 를 완전히 지웁니다. 되살릴 수 없습니다.", l.Count, Kit.Size(l.Sum(f => f.Size))), "완전히 지우기", "취소", true)) continue;
                if (how != How) How = how;
                return how;
            }
        }

        /// <summary>지난 지우기에서 실제로 늘어난 빈 공간이 없는가 (상자에 담았으면 true → 기록에 0)</summary>
        bool _toBox;
        void LogRemoved(string what, long bytes) => Log(what + (_toBox ? " · " + I18n.T("되돌림 상자에 담음") : ""), _toBox ? 0 : bytes);

        /// <summary>파일 지우기 (방법은 확인 창에서) → 지운 개수</summary>
        bool RemoveFiles(List<FEntry> files, string why, out int done, out long freed)
        {
            done = 0; freed = 0; _toBox = false;
            // 제외할 폴더 안의 파일은 목록에 남아 있어도 지우지 않음 (검사 뒤에 제외를 더했을 때)
            var keep = new HashSet<string>(Finder.NotExcluded(files.Select(f => f.Path)), StringComparer.OrdinalIgnoreCase);
            int ex = files.Count(f => !keep.Contains(f.Path));
            files = files.Where(f => keep.Contains(f.Path)).ToList();
            if (ex > 0) Dialogs.Info(this, I18n.F("제외할 폴더 안의 파일 {0}개는 건너뜁니다.", ex));
            if (files.Count == 0) return false;
            string how = AskHow(ref files); if (how == null) return false;
            UndoBox.Result res = null; int n = 0, changed = 0; var gone = files; var list = files;
            Dialogs.Progress(this, how == "box" ? "되돌림 상자에 담는 중" : "지우는 중", async (pr, ct) => await Task.Run(() =>
            {
                if (how == "box") { var by = list.GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase); res = UndoBox.Put(list.Select(f => f.Path), I18n.T(why), UndoBox.Days, ct, pr, (p, s) => Finder.Same(by[p])); n = res.Done; return; }
                var paths = list.Where(Finder.Same).Select(f => f.Path).ToList(); changed = list.Count(f => File.Exists(f.Path)) - paths.Count;
                for (int i = 0; i < paths.Count; i += 200)
                {
                    ct.ThrowIfCancellationRequested();
                    var chunk = paths.Skip(i).Take(200).ToList();
                    n += how == "recycle" ? Finder.Recycle(chunk) : Finder.Delete(chunk);
                    pr((i + chunk.Count) / (double)paths.Count, Path.GetFileName(chunk.Last()));
                }
            }));
            done = n; _toBox = how == "box";
            freed = files.Where(f => !Safe.Exists(f.Path)).Sum(f => f.Size);
            if (res != null) BoxDone(res);
            else if (changed > 0) Dialogs.Info(this, I18n.F("검사한 뒤에 바뀐 파일 {0}개는 그대로 두었습니다. 다시 검사하세요.", changed));
            return true;
        }
        /// <summary>담은 결과 알리기: 못 담은 까닭 + 바로 되돌리기 띠</summary>
        void BoxDone(UndoBox.Result res)
        {
            _home = null;
            if (res.FailCount > 0) Dialogs.Info(this, I18n.F("{0}개는 담지 못하고 그대로 두었습니다.", res.FailCount) + "\n" + res.WhyText);
            if (res.Done == 0) return;
            var ids = res.Batches.ToList();
            Banner(I18n.F("{0}개 ({1}) 를 되돌림 상자에 담았습니다.", res.Done, Kit.Size(res.Bytes)),
                ("되돌리기", () => { Banner(null); int n = 0; var bad = new UndoBox.Result(); foreach (var b in UndoBox.All().Where(b => ids.Contains(b.Dir))) { var r = DoRestore(b, null, null); if (r != null) { n += r.Done; foreach (var w in r.Why) bad.Why[w.Key] = w.Value; } } AfterRestore(n, bad); }, true),
                ("닫기", () => Banner(null), false));
        }
        UndoBox.Result DoRestore(UndoBox.Batch b, ICollection<int> only, string elsewhere)
        {
            UndoBox.Result r = null;
            Dialogs.Progress(this, "되돌리는 중", async (pr, ct) => r = await Task.Run(() => UndoBox.Restore(b, only, elsewhere, ct, pr)));
            return r;
        }
        void AfterRestore(int n, UndoBox.Result r)
        {
            _home = null;
            Log(I18n.F("되돌림 상자에서 {0}개 되돌림", n));
            Dialogs.Info(this, I18n.F("{0}개를 되돌렸습니다.", n) + (r.Renamed > 0 ? "\n" + I18n.F("같은 이름이 이미 있던 {0}개는 이름 뒤에 (되돌림) 을 붙였습니다.", r.Renamed) : "") + (r.FailCount > 0 ? "\n\n" + I18n.F("{0}개는 되돌리지 못해 상자에 그대로 있습니다.", r.FailCount) + "\n" + r.WhyText : ""));
            if (Page == "undo" || Page == "home") RefreshPage();
        }

        // ── 되돌림 상자 페이지 ──
        internal static List<UndoBox.Batch> DemoBox; internal static Dictionary<UndoBox.Batch, List<UndoBox.Item>> DemoItems;
        Control BuildUndo()
        {
            var t = T.Cur; var list = new TList { Checkable = true, Sortable = false };
            list.Col("이름", 350).Col("크기", 90, 1).Col("수정한 날", 130).Col("원래 폴더", 420);
            var page = ListPage("되돌림 상자", "SpaceUp 에서 지운 파일을 잠시 맡아 둡니다. 원래 자리 · 시간 · 속성 그대로 되돌립니다. 상자에 있는 동안은 빈 공간이 늘지 않습니다.", list, out var tools, out var status);
            var back = Btn("되돌리기", BtnKind.Primary); var other = Btn("다른 곳에 꺼내기…"); var look = Btn("미리 열기"); var more = Btn("더 두기"); var purge = Btn("완전히 지우기…");
            tools.Controls.AddRange(new Control[] { back, other, look, more, purge });
            List<UndoBox.Batch> all = null; var items = new Dictionary<UndoBox.Batch, List<UndoBox.Item>>(); const int Max = 300;
            UndoBox.Batch BatchOf(int i) { for (; i >= 0 && i < list.Rows.Count; i--) if (list.Rows[i].Tag is UndoBox.Batch b) return b; return null; }
            UndoBox.Batch Cur() => list.SelectedIndices.Count > 0 ? BatchOf(list.SelectedIndices[0]) : list.Rows.Count > 0 ? BatchOf(0) : null;
            /* 체크한 파일들을 묶음마다. 아무것도 체크하지 않았으면 고른 묶음 전체 (null) */
            List<(UndoBox.Batch b, List<int> ids)> Picked()
            {
                var r = new List<(UndoBox.Batch, List<int>)>(); UndoBox.Batch b = null; List<int> l = null;
                foreach (var row in list.Rows) { if (row.Tag is UndoBox.Batch x) { b = x; l = null; } else if (row.Checked && row.Tag is UndoBox.Item i) { if (l == null) r.Add((b, l = new List<int>())); l.Add(i.Id); } }
                if (r.Count == 0 && Cur() is UndoBox.Batch c) r.Add((c, null));
                return r;
            }
            void Fill()
            {
                var rows = new List<TRow>();
                foreach (var b in all)
                {
                    string until = b.Expired ? I18n.T("기한이 지남") : I18n.F("{0}까지 보관", Day(b.Until));   // 좁은 창에서도 보이게 첫 칸에
                    rows.Add(new TRow(b, b.At.ToString(b.At.Year == DateTime.Now.Year ? "MM-dd HH:mm" : "yyyy-MM-dd") + "   " + b.Why + "  ·  " + until, Kit.Size(b.Size), I18n.F("{0}개", b.Count.ToString("N0")), b.Drive + (b.Expired ? "  ·  " + I18n.T("비울지 정하세요") : "")) { Header = true });
                    var l = items[b]; foreach (var i in l.Take(Max)) rows.Add(new TRow(i, Path.GetFileName(i.Path), i.Dir ? I18n.T("빈 폴더") : Kit.Size(i.Size), i.WriteTime == DateTime.MinValue ? "" : i.WriteTime.ToString("yyyy-MM-dd HH:mm"), Path.GetDirectoryName(i.Path)));
                    if (l.Count > Max) rows.Add(new TRow(null, "      " + I18n.F("… 외 {0}개 (묶음을 통째로 되돌리면 함께 돌아갑니다)", l.Count - Max), "", "", "") { Fore = t.SubText });
                }
                list.SetRows(rows); if (rows.Count > 0 && list.SelectedIndices.Count == 0) list.SelectedIndices.Add(0);
                Status();
            }
            void Status()
            {
                bool any = all != null && all.Count > 0; back.Enabled = other.Enabled = look.Enabled = more.Enabled = purge.Enabled = any;
                if (all == null) { status.Text = I18n.T("불러오는 중…"); return; }
                if (!any) { status.Text = I18n.T("비어 있습니다. 파일을 지울 때 '되돌림 상자에 담기' 를 고르면 여기에 들어옵니다."); return; }
                var live = all.Where(b => !b.Expired).OrderBy(b => b.Until).FirstOrDefault(); int late = all.Count(b => b.Expired), ck = list.CheckedRows.Count(r => r.Tag is UndoBox.Item);
                status.Text = I18n.F("상자가 차지한 공간 {0} · 묶음 {1}개", Kit.Size(all.Sum(b => b.Size)), all.Count) + (late > 0 ? " · " + I18n.F("기한이 지난 묶음 {0}개", late) : "") + (live != null ? " · " + I18n.F("가장 이른 기한 {0}", Day(live.Until)) : "")
                    + "   ·   " + (ck > 0 ? I18n.F("선택 {0}개", ck) : Cur() is UndoBox.Batch c ? I18n.F("고른 묶음: {0}", c.At.ToString("MM-dd HH:mm")) : "");
            }
            async void Load()
            {
                Status();
                if (DemoBox != null) { all = DemoBox; items = DemoItems; Fill(); return; }
                var r = await Task.Run(() => { var a = UndoBox.All(); return (a, a.ToDictionary(b => b, b => { try { return UndoBox.Items(b); } catch { return new List<UndoBox.Item>(); } })); });
                if (list.IsDisposed) return; all = r.Item1; items = r.Item2; Fill();
            }
            void Take(string where)
            {
                int n = 0; var sum = new UndoBox.Result();
                foreach (var (b, ids) in Picked()) { var r = DoRestore(b, ids, where); if (r == null) break; n += r.Done; sum.Renamed += r.Renamed; foreach (var w in r.Why) { sum.Why.TryGetValue(w.Key, out int o); sum.Why[w.Key] = o + w.Value; } }
                AfterRestore(n, sum);
            }
            list.CheckedChanged += Status; list.SelectedIndexChanged += (s, e) => Status();
            back.Click += (s, e) => Take(null);
            other.Click += (s, e) => { using (var fb = new FolderBrowserDialog { Description = I18n.T("꺼내 놓을 폴더를 고르세요"), ShowNewFolderButton = true }) if (fb.ShowDialog(this) == DialogResult.OK) Take(fb.SelectedPath); };
            void Look(UndoBox.Item at)
            {
                var b = at != null ? items.First(kv => kv.Value.Contains(at)).Key : Cur(); if (b == null) return; var l = items[b].Take(2000).ToList(); if (l.Count == 0) return;
                using (var pf = new PeekForm(l.Select(i => new PeekForm.Entry { Name = i.Path, Real = UndoBox.Inside(b, i), Info = Kit.Size(i.Size) + " · " + i.WriteTime.ToString("yyyy-MM-dd") }).ToList(), at == null ? 0 : Math.Max(0, l.IndexOf(at)), false)) pf.ShowDialog(this);
            }
            look.Click += (s, e) => Look(list.SelectedRows.Select(r => r.Tag).OfType<UndoBox.Item>().FirstOrDefault());
            list.RowActivated += r => { if (r.Tag is UndoBox.Item i) Look(i); };
            more.Click += (s, e) => { foreach (var b in Picked().Select(x => x.b).Distinct()) UndoBox.Extend(b, UndoBox.Days); _home = null; Fill(); };
            purge.Click += (s, e) =>
            {
                var pk = Picked(); if (pk.Count > 0 && EmptyBox(pk.Select(x => (x.b, x.ids, x.ids == null ? x.b.Count : x.ids.Count, x.ids == null ? x.b.Size : items[x.b].Where(i => x.ids.Contains(i.Id)).Sum(i => i.Size))).ToList())) RefreshPage();
            };
            Load();
            return page;
        }
        /// <summary>상자에서 완전히 지우기 (꼭 확인). 지웠으면 true</summary>
        bool EmptyBox(List<(UndoBox.Batch b, List<int> ids, int count, long size)> bs)
        {
            if (!Dialogs.Confirm(this, I18n.F("파일 {0}개 · {1} 를 상자에서 완전히 지웁니다.\n이제는 되돌릴 수 없습니다.", bs.Sum(x => x.count).ToString("N0"), Kit.Size(bs.Sum(x => x.size))), "완전히 지우기", "취소", true)) return false;
            long freed = 0; Dialogs.Progress(this, "상자를 비우는 중", async (pr, ct) => await Task.Run(() => { for (int i = 0; i < bs.Count; i++) { ct.ThrowIfCancellationRequested(); pr(i / (double)bs.Count, bs[i].b.Why); freed += UndoBox.Purge(bs[i].b, bs[i].ids); } }));
            Log(I18n.F("되돌림 상자 비움 · {0} 확보", Kit.Size(freed)), freed); _home = null; return true;
        }

        // ── 한눈에: 상자 · 지난주와 비교 · 폴더 지킴이 · 언제 꽉 차나 ──
        sealed class HomeInfo { public List<UndoBox.Batch> Box; public Growth.Report Week; public Dictionary<string, Forecast.Guess> Full = new Dictionary<string, Forecast.Guess>(); public bool HasSnap; }
        static HomeInfo _home; static bool _homeLoading;
        void LoadHome()
        {
            if (_home != null || _homeLoading || DevShot.On) return; _homeLoading = true;
            Task.Run(() =>
            {
                var h = new HomeInfo { Box = UndoBox.All() };
                var last = Snapshots.Latest(); h.HasSnap = last.Count > 0;
                foreach (var i in last.Where(i => i.Root.Length <= 3).Concat(last.Where(i => i.Root.Length > 3)).Take(6)) if ((h.Week = Growth.Week(i.Root)) != null) break;
                if (Labs.On("forecast")) foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady)) h.Full[d.Name] = Forecast.Of(Forecast.Days(d.Name));
                return h;
            }).ContinueWith(tk =>
            {
                _homeLoading = false; if (tk.IsFaulted) { Kit.Log("한눈에 정보: " + tk.Exception.GetBaseException().Message); _home = new HomeInfo { Box = new List<UndoBox.Batch>() }; return; }
                _home = tk.Result; if (_home.Box.Count == 0 && _home.Week == null && !_home.HasSnap && _home.Full.Count == 0) return;   // 보여 줄 것이 없으면 다시 그리지 않음
                try { if (!IsDisposed) BeginInvoke(new Action(() => { if (Page == "home") RefreshPage(); })); } catch { }
            });
        }
        void DriveExtras(TCard card, string drive)
        {
            var h = _home; if (h == null) return; var t = T.Cur;
            var bs = h.Box.Where(b => b.Dir.StartsWith(drive, StringComparison.OrdinalIgnoreCase)).ToList();
            if (bs.Count > 0)
            {
                long late = bs.Where(b => b.Expired).Sum(b => b.Size); var l = L.Text(I18n.F("되돌림 상자가 {0} 를 맡고 있습니다", Kit.Size(bs.Sum(b => b.Size))) + " · " + (late > 0 ? I18n.F("기한이 지난 {0} 는 비울 수 있습니다", Kit.Size(late)) : I18n.F("{0}까지 보관", Day(bs.Min(b => b.Until)))), true);
                if (late > 0) l.ForeColor = t.Warn; var o = Btn("상자 열기"); o.Click += (s, e) => ShowPage("undo"); Full(card, L.Row(o, l));
            }
            if (h.Full.TryGetValue(drive, out var g)) Full(card, Sub("🧪 " + Forecast.Text(g)));
        }
        void WeekCard(FlowLayoutPanel f)
        {
            var w = _home?.Week; var t = T.Cur;
            if (w == null)
            {
                var c0 = new TCard("지난주와 비교", "무엇이 늘었는지 보려면 폴더 크기 기록이 두 번 필요합니다");
                Full(c0, Sub(_home != null && _home.HasSnap ? "첫 기록이 있습니다. 하루 넘게 지난 뒤 다시 기록하면 늘어난 곳을 짚어 줍니다." : "지금 한 번 기록해 두면, 다음에 기록할 때 늘어난 곳을 짚어 줍니다."));
                var now = Btn("지금 기록"); now.Click += (s, e) => RecordNow(Quiet.DailyRoot); Full(c0, L.Row(now, DailyCheck())); f.Controls.Add(c0); return;
            }
            var c = new TCard(w.Days >= 6.5 && w.Days < 7.5 ? I18n.T("지난주와 비교") : I18n.F("{0}과 비교", Growth.Span(w.Days)), I18n.F("{0}   {1} → {2}   전체 {3}", w.Root, w.Old.ToString("MM-dd HH:mm"), w.New.ToString("MM-dd HH:mm"), Growth.Signed(w.Now - w.Was)));
            var up = w.Rows.Where(r => r.Delta > 0).Take(5).ToList();
            if (up.Count == 0) Full(c, Sub("눈에 띄게 늘어난 폴더가 없습니다."));
            foreach (var r in up) { Row(c, Growth.Signed(r.Delta), new RawLine(r.Path + Mark(r), t.Font, t.SubText, T.Dpi(640))); }
            var all = Btn("늘어난 곳 모두 보기"); all.Click += (s, e) => { _mapDir = w.Root; _mapView = 3; _cmp = null; _cmpInfo = null; ShowPage("map"); };
            var again = Btn("지금 기록"); again.Click += (s, e) => RecordNow(w.Root);
            Full(c, L.Row(all, again, DailyCheck())); f.Controls.Add(c);
        }
        static string Mark(Growth.Row r) => r.From != null ? "   (" + I18n.F("{0} 에서 옮겨 온 듯함", r.From) + ")" : r.New ? "   (" + I18n.T("새로 생김") + ")" : r.Gone ? "   (" + I18n.T("없어짐") + ")" : r.Part ? "   (" + I18n.T("따로 나온 아래 폴더는 빼고") + ")" : "";
        TCheck DailyCheck()
        {
            var ck = new TCheck("SpaceUp 을 연 날마다 뒤에서 한 번 기록") { Checked = Quiet.Daily }; ck.Margin = new Padding(T.Dpi(8), T.Dpi(5), 0, 0);
            ck.CheckedChanged += (s, e) => { Kit.Set("map.daily", ck.Checked); if (ck.Checked) StartBackground(); }; return ck;
        }
        void RecordNow(string root)
        {
            if (Dialogs.Progress(this, "폴더 크기 기록", async (pr, ct) => { pr(-1, I18n.F("{0} 를 훑는 중… (파일은 읽지 않고 크기만 봅니다)", root)); await Task.Run(() => Quiet.Record(root, ct, false)); })) { _home = null; if (Page == "home") RefreshPage(); }
        }

        // 폴더 지킴이
        static bool _measuring;
        void GuardCard(FlowLayoutPanel f)
        {
            var t = T.Cur; var gs = Guards.All;
            var c = new TCard("폴더 지킴이", gs.Count == 0 ? "커지면 안 되는 폴더에 한도와 까닭을 적어 두면, SpaceUp 을 열 때 넘었는지 알려 줍니다. 알리기만 하고 지우지 않습니다." : "한도를 넘으면 알리기만 하고, 지우지는 않습니다");
            foreach (var g0 in gs)
            {
                var g = g0; Full(c, new RawLine(g.Path, t.Bold, t.Text, T.Dpi(700)));
                if (g.Why.Length > 0) Full(c, new RawLine("“" + g.Why + "”", t.Font, t.SubText, T.Dpi(700)));
                string say = g.Missing ? I18n.T("폴더가 없습니다 (드라이브가 빠졌거나 이름이 바뀜)") : g.Size < 0 ? I18n.T("아직 재지 않았습니다") : I18n.F("{0} / 한도 {1}", Kit.Size(g.Size), Kit.Size(g.Limit)) + (g.Over ? "  ·  " + I18n.F("{0} 넘음", Kit.Size(g.Size - g.Limit)) : "") + (g.Week() is var w && w != null ? "  ·  " + I18n.F("{0}보다 {1}", Growth.Span(w.Value.days), Growth.Signed(w.Value.delta)) : "") + "  ·  " + I18n.F("{0} 에 잼", g.At.ToString("MM-dd HH:mm"));
                if (g.Size >= 0 && !g.Missing) { var bar = new TProgress(T.Dpi(420)) { Value = Math.Min(1, g.Size / (double)g.Limit) }; if (g.Over) bar.BarColor = t.Danger; else if (g.Near) bar.BarColor = t.Warn; Full(c, bar); }
                var sl = L.Text(say, true, 900); if (g.Over || g.Missing) sl.ForeColor = g.Over ? t.Danger : t.Warn; Full(c, sl);
                var grow = Btn("무엇이 늘었나"); grow.Click += (s, e) => { _mapDir = g.Path; _mapView = 3; _cmp = null; _cmpInfo = null; ShowPage("map"); };
                var big = Btn("큰 파일 보기"); big.Click += (s, e) => { _customRoot = g.Path; _rangeSel = -2; _large = null; ShowPage("large"); };
                var edit = Btn("한도 바꾸기"); edit.Click += (s, e) => EditGuard(g.Path);
                var del = Btn("그만 지키기"); del.Click += (s, e) => { if (Dialogs.Confirm(this, I18n.F("{0}\n한도와 잰 기록만 없앱니다. 폴더는 그대로입니다.", g.Path), "그만 지키기")) { Guards.Remove(g.Path); RefreshPage(); } };
                Full(c, L.Row(grow, big, edit, del));
            }
            var add = Btn("폴더 더하기…"); add.Click += (s, e) => { using (var fb = new FolderBrowserDialog { Description = I18n.T("지켜볼 폴더를 고르세요") }) if (fb.ShowDialog(this) == DialogResult.OK) EditGuard(fb.SelectedPath); };
            if (gs.Count == 0) Full(c, add);
            else { var re = Btn("지금 다시 재기"); re.Enabled = !_measuring; re.Click += (s, e) => MeasureGuards(gs.ToList(), true); Full(c, L.Row(add, re)); }
            f.Controls.Add(c);
        }
        internal void EditGuard(string path)
        {
            var old = Guards.All.FirstOrDefault(g => g.Path.TrimEnd('\\').Equals(path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)); TNumber num = null; TInput why = null; TCombo unit = null;
            long lim = old?.Limit ?? 20L << 30; bool gb = lim >= 1L << 30;
            int r = Dialogs.Custom(this, "폴더 지킴이", "이 크기를 넘으면 알려 주세요", new[] { "저장", "취소" }, b =>
            {
                b.Body.Controls.Add(new RawLine(path, T.Cur.Bold, T.Cur.Text, T.Dpi(440)) { Margin = new Padding(0, 0, 0, T.Dpi(6)) });
                num = new TNumber(1, 100000, 110) { Value = Math.Max(1, Math.Round((decimal)(lim / (gb ? 1073741824.0 : 1048576.0)))) }; unit = new TCombo(T.Dpi(90), "GB", "MB") { SelectedIndex = gb ? 0 : 1 };
                b.Body.Controls.Add(L.Row(num, unit));
                var wl = L.Text("까닭 (나중에 볼 나에게 한 줄, 비워도 됩니다)"); wl.Margin = new Padding(0, T.Dpi(10), 0, T.Dpi(2)); b.Body.Controls.Add(wl);
                why = new TInput(T.Dpi(440)); why.Box.MaxLength = 200; why.Box.Text = old?.Why ?? ""; Cue(why.Box, I18n.T("예: 받은 파일은 한 달에 한 번 비우기로 했다")); b.Body.Controls.Add(why);
            }, 520);
            if (r != 0) return;
            var ng = Guards.Set(path, (long)num.Value * (unit.SelectedIndex == 0 ? 1L << 30 : 1L << 20), why.Box.Text);
            if (Page == "home") RefreshPage(); MeasureGuards(new List<Guards.Guard> { ng }, false);
        }
        async void MeasureGuards(List<Guards.Guard> gs, bool wait)
        {
            if (_measuring || gs.Count == 0 || DevShot.On) return; _measuring = true;
            try
            {
                if (wait) Dialogs.Progress(this, "폴더 재는 중", async (pr, ct) => await Task.Run(() => { for (int i = 0; i < gs.Count; i++) { pr(i / (double)gs.Count, gs[i].Path); Guards.Measure(gs[i], ct, false); } }));
                else await Task.Factory.StartNew(() => { foreach (var g in gs) Guards.Measure(g, _bg.Token); }, _bg.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                Guards.Save();
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Kit.Log("폴더 지킴이: " + ex.Message); }
            finally { _measuring = false; }
            if (IsDisposed) return;
            if (Page == "home") RefreshPage();
            var over = gs.FirstOrDefault(g => g.Over && !_told.Contains(g.Path)); if (over == null || wait || Page == "home") return;
            _told.Add(over.Path);
            Banner(I18n.F("{0} 이(가) 한도를 {1} 넘었습니다.", over.Path, Kit.Size(over.Size - over.Limit)), ("보기", () => { Banner(null); ShowPage("home"); }, true), ("닫기", () => Banner(null), false));
        }
        static readonly HashSet<string> _told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // ── 뒤에서 하는 일: 켜 둔 것이 하나도 없으면 타이머도 만들지 않음 ──
        readonly CancellationTokenSource _bg = new CancellationTokenSource(); System.Windows.Forms.Timer _bgTimer; bool _bgBusy;
        static bool BackgroundWanted => Quiet.Daily || Guards.All.Count > 0 || Labs.On("forecast") || UndoBox.AutoEmpty;
        internal void StartBackground()
        {
            if (_bgTimer != null || DevShot.On || !BackgroundWanted) return;
            _bgTimer = new System.Windows.Forms.Timer { Interval = 15000 };
            _bgTimer.Tick += async (s, e) =>
            {
                _bgTimer.Interval = 30 * 60000; if (_bgBusy) return; _bgBusy = true;
                try
                {
                    if (Labs.On("forecast")) await Task.Run(() => Forecast.Note());
                    if (UndoBox.AutoEmpty) { long n = await Task.Run(() => { long x = 0; foreach (var b in UndoBox.All().Where(b => b.Expired)) x += UndoBox.Purge(b); return x; }); if (n > 0) { Log(I18n.F("기한이 지난 되돌림 상자 묶음을 비움 · {0}", Kit.Size(n)), n); _home = null; } }
                    var due = Guards.All.Where(Guards.Due).ToList(); if (due.Count > 0) MeasureGuards(due, false);
                    if (Quiet.Daily && Quiet.DailyDue) { string root = Quiet.DailyRoot; await Task.Factory.StartNew(() => Quiet.Record(root, _bg.Token), _bg.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default); _home = null; if (!IsDisposed && Page == "home") RefreshPage(); }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Kit.Log("뒤에서 하는 일: " + ex.Message); }
                finally { _bgBusy = false; }
            };
            _bgTimer.Start(); FormClosed += (s, e) => { _bgTimer.Dispose(); _bg.Cancel(); };
        }

        // ── 설정: 지우기 · 되돌림 상자 ──
        void DeleteCard(FlowLayoutPanel f)
        {
            var c = new TCard("지우기", "중복 · 큰 파일 · 안 쓰는 파일 · 닮은 사진 · 빈 폴더를 지울 때 (지울 때마다 바꿀 수 있음)"); string grp = "sethow" + Environment.TickCount;
            for (int i = 0; i < 3; i++) { string h = Hows[i]; var o = new TCheck(HowNames[i], true, grp) { Checked = How == h }; o.CheckedChanged += (s, e) => { if (((TCheck)s).Checked) How = h; }; Full(c, o); }
            var opts = new[] { 3, 7, 14, 30, 90 }; var d = new TCombo(T.Dpi(140), opts.Select(x => (object)I18n.F("{0}일", x)).ToArray()) { SelectedIndex = Math.Max(0, Array.FindIndex(opts, x => x >= UndoBox.Days)) };
            d.SelectedIndexChanged += (s, e) => Kit.Set("box.days", opts[d.SelectedIndex]); Row(c, "상자에 두는 기간", d);
            var a = new TCheck("기한이 지나면 묻지 않고 비우기") { Checked = UndoBox.AutoEmpty }; a.CheckedChanged += (s, e) => { Kit.Set("box.auto", a.Checked); if (a.Checked) StartBackground(); }; Full(c, a);
            Full(c, Sub("꺼 두면 기한이 지나도 그대로 두고, 한눈에 화면에서 비울지 묻습니다. SpaceUp 을 제거해도 상자 안의 파일은 드라이브의 $SpaceUp.Box 폴더에 남으니, 제거하기 전에 되돌리거나 비우세요."));
            Full(c, Sub("정크 정리는 다시 만들어지는 임시 파일만 다루므로 바로 지웁니다. 정리할 때 '되돌림 상자에 먼저 담기' 를 고를 수도 있습니다."));
            f.Controls.Add(c);
        }

        // ── 닮은 사진 고르기 ──
        static List<PhotoGroup> _photos;
        void PickPhotos()
        {
            var roots = CurRoots(); int dist = (int)Kit.GetNum("lab.similar.dist", 6); List<PhotoGroup> res = null;
            if (!Dialogs.Progress(this, "닮은 사진 찾기", async (pr, ct) => res = await Task.Run(() => Photos.Find(roots, dist, ct, pr)))) return;
            string un = Photos.Unread > 0 ? "\n" + I18n.F("읽지 못한 사진 {0}장은 뺐습니다 (webp · heic 등).", Photos.Unread) : ""; string cl = Safe.CloudSkipped > 0 ? "\n" + CloudNote() : "";
            if (res.Count == 0) { Dialogs.Info(this, I18n.T("닮은 사진이 없습니다.") + un + cl); return; }
            _photos = res; if (un.Length + cl.Length > 0) Dialogs.Info(this, I18n.F("닮은 사진 묶음 {0}개를 찾았습니다.", res.Count) + un + cl);
            List<FEntry> pick; using (var f = new PhotoPickForm(res)) { f.ShowDialog(this); pick = f.Chosen; }
            if (pick == null || pick.Count == 0) return;
            // 묶음마다 남길 사진이 아직 그대로 있는지 다시 확인
            var bad = res.Where(g => !g.Photos.Any(p => !pick.Any(x => x.Path == p.File.Path) && Finder.Same(p.File))).SelectMany(g => g.Photos).Select(p => p.File.Path).ToList();
            if (bad.Count > 0) { pick = pick.Where(x => !bad.Contains(x.Path)).ToList(); Dialogs.Info(this, "남길 사진이 그새 바뀌었거나 없어진 묶음은 건너뜁니다."); }
            if (pick.Count > 0 && RemoveFiles(pick, "닮은 사진", out int n, out long freed)) LogRemoved(I18n.F("닮은 사진 {0}장 지움 · {1}", n, Kit.Size(freed)), freed);
        }
        static string CloudNote() => I18n.F("클라우드에만 있는 파일 {0}개는 뺐습니다 (지우면 클라우드에서도 지워짐).", Safe.CloudSkipped);

        /// <summary>목록에서 고른 것(없으면 체크한 것)을 미리 열기</summary>
        void PeekRows(TList list)
        {
            var rows = list.CheckedRows.Where(r => r.Tag is FEntry).ToList(); var sel = list.SelectedRows.Where(r => r.Tag is FEntry).ToList();
            if (sel.Count > 1 || rows.Count == 0) rows = sel.Count > 1 ? sel : list.Rows.Where(r => r.Tag is FEntry).Take(5000).ToList(); if (rows.Count == 0) return;
            int at = sel.Count > 0 ? rows.IndexOf(sel[0]) : 0; if (at < 0) { rows = sel; at = 0; }
            using (var pf = new PeekForm(rows.Select(r => { var f = (FEntry)r.Tag; return new PeekForm.Entry { Name = f.Path, Real = f.Path, Info = Kit.Size(f.Size) + " · " + f.Write.ToString("yyyy-MM-dd") }; }).ToList(), at, false)) pf.ShowDialog(this);
        }
        void HookPeek(TList list, TButton b)
        {
            b.Click += (s, e) => PeekRows(list); list.KeyDown += (s, e) => { if (e.KeyCode == Keys.F3) { PeekRows(list); e.Handled = true; } };
            list.RowMenu = r => { if (!(r.Tag is FEntry f)) return null; var m = new ContextMenuStrip { Renderer = new TMenuRenderer() }; m.Items.Add(I18n.T("미리 열기"), null, (s, e) => PeekRows(list)); m.Items.Add(I18n.T("위치 열기"), null, (s, e) => Kit.Reveal(f.Path)); return m; };
        }

        // ── 화면 찍기용 예시 (모두 지어낸 것) ──
        static void DemoMore()
        {
            string home = @"C:\Users\minji"; var now = DateTime.Now;
            UndoBox.Batch B(string why, double ago, int days, params (string p, long mb, int old)[] fs)
            {
                var b = new UndoBox.Batch { Dir = @"C:\$SpaceUp.Box\" + now.AddDays(-ago).ToString("yyyyMMdd-HHmmss"), Why = I18n.T(why), At = now.AddDays(-ago), Until = now.AddDays(-ago + days), Count = fs.Length, Size = fs.Sum(f => f.mb << 20) };
                DemoItems[b] = fs.Select((f, i) => new UndoBox.Item { Id = i, Path = Path.Combine(home, f.p), Size = f.mb << 20, Write = now.AddDays(-f.old).ToFileTimeUtc() }).ToList(); DemoBox.Add(b); return b;
            }
            DemoBox = new List<UndoBox.Batch>(); DemoItems = new Dictionary<UndoBox.Batch, List<UndoBox.Item>>();
            B("큰 파일", 0.1, 14, (@"Videos\화면 녹화 2026-03-11.mkv", 4300, 289), (@"Downloads\ubuntu-24.04-desktop-amd64.iso", 6100, 410));
            B("닮은 사진", 3, 14, (@"Pictures\제주\IMG_2041.jpg", 5, 200), (@"Pictures\제주\IMG_2043.jpg", 5, 200), (@"Pictures\제주\IMG_2044.jpg", 6, 200));
            B("안 쓰는 파일", 16, 14, (@"Documents\옛 과제\발표 자료.pptx", 84, 900), (@"Documents\옛 과제\실험 영상.mov", 720, 905));
            var rows = new List<Growth.Row>
            {
                new Growth.Row { Path = home + @"\Videos\Captures", Was = 41L << 30, Now = 55L << 30, Delta = 14L << 30 }, new Growth.Row { Path = @"C:\Program Files\Steam\steamapps\common\Space Game", Now = 9L << 30, Delta = 9L << 30, New = true },
                new Growth.Row { Path = home + @"\Downloads", Was = 12L << 30, Now = 18L << 30, Delta = 6L << 30 }, new Growth.Row { Path = @"C:\Windows\SoftwareDistribution\Download", Was = 5L << 30, Now = 2L << 30, Delta = -3L << 30 },
                new Growth.Row { Path = home + @"\Pictures\제주 2026", From = home + @"\Desktop\제주", Was = 0, Now = 7L << 30, Delta = 0, New = true }, new Growth.Row { Path = home + @"\AppData\Local", Was = 18L << 30, Now = 19L << 30, Delta = 1L << 30, Part = true },
            };
            _demoWeek = new Growth.Report { Root = "C:\\", Old = now.AddDays(-7.1), New = now.AddHours(-1), Was = 341L << 30, Now = (368L << 30) + (300L << 20), Rows = rows, Rest = 300L << 20 };
            _home = new HomeInfo { Box = DemoBox, Week = _demoWeek, HasSnap = true };
            if (Labs.On("forecast")) _home.Full["C:\\"] = new Forecast.Guess { State = "ok", PerDay = 1.6 * (1L << 30), Lo = 68, Hi = 97 };
            Guards.Reload(new List<Guards.Guard>
            {
                new Guards.Guard { Path = home + @"\Downloads", Limit = 15L << 30, Why = I18n.En ? "I empty this folder once a month" : "받은 파일은 한 달에 한 번 비우기로 했다", Size = 18L << 30, At = now.AddMinutes(-12), Hist = { (now.AddDays(-7), 12L << 30), (now, 18L << 30) } },
                new Guards.Guard { Path = home + @"\Videos\Captures", Limit = 80L << 30, Size = 55L << 30, At = now.AddMinutes(-12), Hist = { (now.AddDays(-7), 41L << 30), (now, 55L << 30) } },
            });
        }
        internal static List<PeekForm.Entry> DemoPeek; internal static List<PhotoGroup> DemoPhotos;
        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page)
        {
            foreach (var d in base.DevDialogs(page)) yield return d;
            KeyValuePair<string, Action> D(string k, Action a) => new KeyValuePair<string, Action>(k, a);
            if (page == "large") yield return D("how", () => { var l = _large.ToList(); AskHow(ref l); });
            if (page == "large" && DemoPeek != null) for (int i = 0; i < DemoPeek.Count; i++) { int n = i; yield return D("peek" + n, () => { using (var f = new PeekForm(DemoPeek, n, true)) f.ShowDialog(this); }); }
            if (page == "dupes" && DemoPhotos != null) for (int i = 0; i < Math.Min(2, DemoPhotos.Count); i++) { int n = i; yield return D("photos" + n, () => { using (var f = new PhotoPickForm(DemoPhotos)) { f.Shown += (s, e) => { f.Go(n); if (n == 0) f.TestTake(); }; f.ShowDialog(this); } }); }
            if (page == "home") yield return D("guard", () => EditGuard(Guards.All[0].Path));
            if (page == "junk") yield return D("clean", CleanJunk);
        }
    }
}
