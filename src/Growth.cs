// 무엇이 늘었나: 두 기록(스냅숏)을 비교해 '늘어난 자리' 를 한 번씩만 짚는다. 조용한 기록(한 스레드 · 낮은 순위 · 메모리에 쌓지 않음)과 폴더 지킴이.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NowKit;

namespace StoraNow
{
    public static class Growth
    {
        public sealed class Row
        {
            public string Path, From; public long Was, Now, Delta; public bool New, Gone;
            /// <summary>이 폴더에서 바로 늘고 준 만큼만인가 (아래 폴더가 따로 나와 있음)</summary>
            public bool Part;
        }
        public sealed class Report { public DateTime Old, New; public string Root; public long Was, Now; public List<Row> Rows = new List<Row>(); public long Rest; public double Days => (New - Old).TotalDays; }

        /// <summary>작은 변화로 볼 크기: 전체의 1/2000, 1 MB ~ 100 MB 사이</summary>
        public static long MinFor(long rootSize) => Math.Max(1L << 20, Math.Min(100L << 20, rootSize / 2000));

        /// <summary>
        /// 늘어난 만큼을 가장 깊은 폴더에 한 번씩만 돌림. min 보다 작은 변화는 위 폴더로 모으고, 그래도 작으면 '그 밖'.
        /// 통째로 새로 생긴(없어진) 폴더는 맨 위 하나만. 크기 · 파일 수가 똑같이 사라지고 나타난 폴더는 옮긴 것으로 보고 짝지음.
        /// </summary>
        public static Report Compare(string root, Dictionary<string, (long size, int files)> old, Dictionary<string, (long size, int files)> now, long min = 0)
        {
            root = root.Length > 3 ? root.TrimEnd('\\') : root;
            old.TryGetValue(root, out var o0); now.TryGetValue(root, out var n0);
            var rep = new Report { Root = root, Was = o0.size, Now = n0.size };
            if (min <= 0) min = MinFor(Math.Max(o0.size, n0.size));
            var kids = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in now.Keys.Concat(old.Keys.Where(k => !now.ContainsKey(k))))
            {
                if (p.Equals(root, StringComparison.OrdinalIgnoreCase)) continue;
                string par = Path.GetDirectoryName(p); if (par == null) continue;
                if (!kids.TryGetValue(par, out var l)) kids[par] = l = new List<string>(); l.Add(p);
            }
            long Visit(string p, int depth)
            {
                bool inOld = old.TryGetValue(p, out var o), inNow = now.TryGetValue(p, out var n); long d = n.size - o.size;
                if (p != root && inOld != inNow)
                {
                    if (Math.Abs(d) < min) return d;
                    rep.Rows.Add(new Row { Path = p, Was = o.size, Now = n.size, Delta = d, New = inNow, Gone = inOld }); return 0;
                }
                long own = d, carry = 0; bool split = false;
                if (depth < 400 && kids.TryGetValue(p, out var l)) foreach (var k in l) { old.TryGetValue(k, out var ko); now.TryGetValue(k, out var kn); long kd = kn.size - ko.size; own -= kd; long c = Visit(k, depth + 1); carry += c; if (c != kd) split = true; }
                own += carry;
                if (p == root || Math.Abs(own) < min) { if (p == root) { rep.Rest = own; if (Math.Abs(own) >= min) { rep.Rest = 0; rep.Rows.Add(new Row { Path = p, Was = o.size, Now = n.size, Delta = own, Part = split }); } } return own; }
                rep.Rows.Add(new Row { Path = p, Was = o.size, Now = n.size, Delta = own, Part = split }); return 0;
            }
            Visit(root, 0);
            // 옮기거나 이름을 바꾼 폴더
            foreach (var g in rep.Rows.Where(r => r.Gone).ToList())
            {
                var to = rep.Rows.FirstOrDefault(r => r.New && r.From == null && r.Now == g.Was && now[r.Path].files == old[g.Path].files);
                if (to != null) { to.From = g.Path; to.Delta = 0; rep.Rows.Remove(g); }
            }
            rep.Rows = rep.Rows.OrderByDescending(r => Math.Abs(r.Delta)).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();
            return rep;
        }

        /// <summary>이 위치의 가장 새 기록을 7일쯤 전 기록과 비교. 비교할 것이 없으면 null</summary>
        public static Report Week(string root)
        {
            var list = Snapshots.List(root); var now = list.FirstOrDefault(); var old = Snapshots.WeekBefore(list, now);
            if (old == null) return null;
            var r = Compare(root, Snapshots.Load(old), Snapshots.Load(now)); r.Old = old.At; r.New = now.At; return r;
        }
        public static string Span(double days) => days < 1.5 ? I18n.T("하루 전") : days >= 6.5 && days < 7.5 ? I18n.T("지난주") : I18n.F("{0}일 전", (int)Math.Round(days));
        public static string Signed(long d) => d == 0 ? "0" : (d > 0 ? "+" : "−") + Kit.Size(Math.Abs(d));
    }

    /// <summary>조용한 기록: 한 스레드로, CPU · 디스크 순위를 '배경' 으로 낮춰, 훑으면서 바로 파일에 씀</summary>
    public static class Quiet
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr h, int p);

        /// <summary>훑어서 스냅숏 하나를 남김. (전체 크기, 파일 수)</summary>
        public static (long size, int files) Record(string root, CancellationToken ct, bool background = true)
        {
            root = Path.GetFullPath(root); if (root.Length > 3) root = root.TrimEnd('\\');
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
            string f = Snapshots.NewFile(root, DateTime.Now), tmp = f + ".tmp";
            bool low = background && SetThreadPriority(GetCurrentThread(), 0x10000 /*THREAD_MODE_BACKGROUND_BEGIN*/);
            try
            {
                (long, int) r;
                using (var fs = File.Create(tmp)) using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest)) using (var w = new StreamWriter(gz, new UTF8Encoding(false)))
                {
                    w.WriteLine("#root\t" + root); w.WriteLine(Snapshots.SpaceLine(root));
                    r = Visit(root, w, ct, true, new byte[1 << 16]);
                }
                if (File.Exists(f)) File.Delete(f); File.Move(tmp, f); Snapshots.Thin(root);
                return r;
            }
            catch { try { File.Delete(tmp); } catch { } throw; }
            finally { if (low) SetThreadPriority(GetCurrentThread(), 0x20000 /*…_END*/); }
        }
        static (long size, int files) Visit(string dir, StreamWriter w, CancellationToken ct, bool top, byte[] buf)
        {
            ct.ThrowIfCancellationRequested();
            long size = 0; int files = 0; var subs = new List<string>();
            FastFs.Sum(dir, subs, buf, ref size, ref files);
            foreach (var s in subs) { var r = Visit(s, w, ct, false, buf); size += r.size; files += r.files; }
            if (top || size >= 1 << 20) w.WriteLine(dir + "\t" + size + "\t" + files);
            return (size, files);
        }

        // ── 앱이 켜져 있는 동안 하루 한 번 (설정에서 켰을 때만) ──
        public static bool Daily => Kit.GetBool("map.daily", false);
        public static string DailyRoot { get { var r = Kit.Get("map.daily.root", ""); return r.Length > 0 && Directory.Exists(r) ? r : Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)); } }
        public static bool DailyDue { get { var l = Snapshots.List(DailyRoot).FirstOrDefault(); return l == null || (DateTime.Now - l.At).TotalHours >= 20; } }
    }

    /// <summary>폴더 지킴이: 폴더마다 정해 둔 한도와 그 까닭. 재서 알려 주기만 하고, 스스로 지우지 않는다</summary>
    public static class Guards
    {
        public sealed class Guard
        {
            public string Path, Why = ""; public long Limit, Size = -1; public DateTime At; public bool Missing;
            public List<(DateTime at, long size)> Hist = new List<(DateTime, long)>();
            public bool Over => Size > Limit; public bool Near => !Over && Size >= Limit * 0.9;
            /// <summary>7일쯤 전보다 얼마나 늘었나 (기록이 모자라면 null)</summary>
            public (long delta, double days)? Week()
            {
                if (Hist.Count < 2) return null;
                var o = Hist.Take(Hist.Count - 1).Where(h => (At - h.at).TotalHours >= 20).OrderBy(h => Math.Abs((At - h.at).TotalDays - 7)).Cast<(DateTime at, long size)?>().FirstOrDefault();
                return o == null ? ((long, double)?)null : (Size - o.Value.size, (At - o.Value.at).TotalDays);
            }
        }
        static string File_ => Path.Combine(Kit.DataDir, "guards.json");
        static List<Guard> _all;
        public static List<Guard> All => _all ?? (_all = Load());
        internal static void Reload(List<Guard> demo = null) => _all = demo;
        static List<Guard> Load()
        {
            var r = new List<Guard>();
            try
            {
                if (File.Exists(File_))
                    foreach (var o in MiniJson.Arr(MiniJson.Get(MiniJson.Parse(File.ReadAllText(File_, Encoding.UTF8)), "folders")) ?? new List<object>())
                    {
                        var g = new Guard { Path = MiniJson.Str(o, "path"), Why = MiniJson.Str(o, "why") ?? "", Limit = (long)MiniJson.Num(o, 0, "limit"), Size = (long)MiniJson.Num(o, -1, "size") };
                        if (string.IsNullOrEmpty(g.Path) || g.Limit <= 0) continue;
                        DateTime.TryParse(MiniJson.Str(o, "at"), null, System.Globalization.DateTimeStyles.RoundtripKind, out g.At);
                        foreach (var h in MiniJson.Arr(MiniJson.Get(o, "history")) ?? new List<object>()) if (DateTime.TryParse(MiniJson.Str(h, "at"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var at)) g.Hist.Add((at, (long)MiniJson.Num(h, 0, "size")));
                        r.Add(g);
                    }
            }
            catch (Exception ex) { Kit.Log("폴더 지킴이 읽기 실패: " + ex.Message); try { File.Copy(File_, File_ + ".bad", true); } catch { } }
            return r;
        }
        public static void Save()
        {
            var d = new Dictionary<string, object> { ["folders"] = All.Select(g => (object)new Dictionary<string, object> { ["path"] = g.Path, ["limit"] = (double)g.Limit, ["why"] = g.Why, ["size"] = (double)g.Size, ["at"] = g.At.ToString("o"),
                ["history"] = g.Hist.Select(h => (object)new Dictionary<string, object> { ["at"] = h.at.ToString("o"), ["size"] = (double)h.size }).ToList() }).ToList() };
            string tmp = File_ + ".tmp"; File.WriteAllText(tmp, MiniJson.Write(d), new UTF8Encoding(false));
            if (File.Exists(File_)) File.Replace(tmp, File_, null); else File.Move(tmp, File_);
        }
        public static Guard Set(string path, long limit, string why)
        {
            path = Path.GetFullPath(path); if (path.Length > 3) path = path.TrimEnd('\\');
            var g = All.FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (g == null) All.Add(g = new Guard { Path = path });
            g.Limit = limit; g.Why = (why ?? "").Trim(); Save(); return g;
        }
        public static bool Remove(string path) { int n = All.RemoveAll(x => x.Path.TrimEnd('\\').Equals(path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)); if (n > 0) Save(); return n > 0; }

        /// <summary>재기 (기록도 남겨 '무엇이 늘었나' 를 볼 수 있게). 하루에 하나씩 60일치만 둠</summary>
        public static void Measure(Guard g, CancellationToken ct, bool background = true)
        {
            if (!Directory.Exists(g.Path)) { g.Missing = true; return; }
            var r = Quiet.Record(g.Path, ct, background);
            g.Missing = false; g.Size = r.size; g.At = DateTime.Now;
            if (g.Hist.Count > 1 && g.Hist[g.Hist.Count - 1].at.Date == g.At.Date) g.Hist.RemoveAt(g.Hist.Count - 1);
            g.Hist.Add((g.At, g.Size)); if (g.Hist.Count > 60) g.Hist.RemoveRange(0, g.Hist.Count - 60);
        }
        public static bool Due(Guard g) => (DateTime.Now - g.At).TotalHours >= 6;
    }

    /// <summary>🧪 언제 꽉 차나: 하루 한 줄씩 적어 둔 남은 공간으로 느린 흐름만 짐작 (켜 두었을 때만 적음)</summary>
    public static class Forecast
    {
        static string File_ => Path.Combine(Kit.DataDir, "space.tsv");
        /// <summary>오늘 줄 적기 (하루에 드라이브마다 하나, 400일치)</summary>
        public static void Note()
        {
            string day = DateTime.Now.ToString("yyyy-MM-dd"); var lines = Lines();
            foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed && d.IsReady) { lines.RemoveAll(l => l.StartsWith(day + "\t" + d.Name + "\t")); lines.Add(day + "\t" + d.Name + "\t" + d.TotalSize + "\t" + d.TotalFreeSpace); }
            string old = DateTime.Now.AddDays(-400).ToString("yyyy-MM-dd"); lines.RemoveAll(l => string.CompareOrdinal(l, old) < 0);
            File.WriteAllLines(File_, lines);
        }
        static List<string> Lines() { try { return File.Exists(File_) ? File.ReadAllLines(File_).Where(l => l.Split('\t').Length == 4).ToList() : new List<string>(); } catch { return new List<string>(); } }
        public static List<(DateTime day, long free)> Days(string drive)
        {
            var r = new List<(DateTime, long)>(); long total = -1;
            foreach (var l in Enumerable.Reverse(Lines()))
            {
                var p = l.Split('\t'); if (!p[1].Equals(drive, StringComparison.OrdinalIgnoreCase) || !DateTime.TryParse(p[0], out var d) || !long.TryParse(p[2], out var t) || !long.TryParse(p[3], out var f)) continue;
                if (total < 0) total = t; else if (t != total) break;   // 디스크를 바꾸거나 나눈 뒤의 것만
                r.Add((d, f));
            }
            r.Reverse(); return r;
        }
        public sealed class Guess { public string State; public int Have; public double Lo, Hi, PerDay; }
        /// <summary>
        /// 기록 두 개씩의 기울기 가운데값(Theil–Sen)으로 하루에 주는 양을 잼: 한 번 크게 지우거나 받은 날에 흔들리지 않게.
        /// State: few (기록이 모자람) · steady (줄지 않음) · unsure (늘었다 줄었다) · ok (Lo ~ Hi 일 뒤)
        /// </summary>
        public static Guess Of(List<(DateTime day, long free)> days)
        {
            days = days.Where(d => (days[days.Count - 1].day - d.day).TotalDays <= 60).ToList();
            var g = new Guess { Have = days.Count, State = "few" };
            if (days.Count < 5 || (days[days.Count - 1].day - days[0].day).TotalDays < 7) return g;
            var s = new List<double>();
            for (int i = 0; i < days.Count; i++) for (int j = i + 1; j < days.Count; j++) s.Add((days[i].free - days[j].free) / (days[j].day - days[i].day).TotalDays);
            s.Sort(); double Q(double q) => s[(int)Math.Min(s.Count - 1, Math.Max(0, q * (s.Count - 1)))];
            double mid = Q(0.5), lo = Q(0.3), hi = Q(0.7), free = days[days.Count - 1].free;
            g.PerDay = mid;
            if (mid < 1 << 20 || hi <= 0 || free / mid > 3650) { g.State = "steady"; return g; }
            if (lo <= 0 || hi / lo > 4) { g.State = "unsure"; return g; }
            g.State = "ok"; g.Lo = free / hi; g.Hi = free / lo; return g;
        }
        public static string Text(Guess g)
        {
            if (g.State == "few") return I18n.F("기록 {0}일째입니다. 5일 넘게, 일주일에 걸쳐 모이면 짐작합니다 (SpaceUp 을 연 날만 적습니다).", g.Have);
            if (g.State == "steady") return I18n.T("요즘은 거의 줄지 않습니다.");
            if (g.State == "unsure") return I18n.T("늘었다 줄었다 해서 짐작할 수 없습니다.");
            return I18n.F("하루에 {0} 쯤 줄고 있습니다. 이대로면 {1} 뒤에 꽉 찹니다.", Kit.Size(g.PerDay), Range(g.Lo, g.Hi));
        }
        static string Range(double lo, double hi)
        {
            if (hi < 45) return I18n.F("{0}~{1}일", Math.Max(1, (int)lo), Math.Max(2, (int)Math.Ceiling(hi)));
            if (hi < 700) return I18n.F("{0}~{1}달", Math.Max(1, (int)(lo / 30)), Math.Max(2, (int)Math.Ceiling(hi / 30)));
            return I18n.F("{0}년 넘게 지난", Math.Max(1, (int)(lo / 365)));
        }
    }
}
