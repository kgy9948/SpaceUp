// 되돌림 상자: 지운 파일을 같은 드라이브의 상자 폴더로 '이름만 바꿔' 옮겨 두고, 원래 자리 · 시간 · 속성 그대로 되돌린다.
//  - 상자는 드라이브마다 하나:  X:\$SpaceUp.Box\<묶음>\list.tsv + f\<천 단위>\<번호>   (같은 볼륨 안 이름 바꾸기라 빠르고, 공간이 더 들지 않음)
//  - 목록을 먼저 디스크에 다 쓴 뒤에 하나씩 옮긴다. 중간에 꺼져도 '상자 안에 있는 번호' = 되돌릴 수 있는 파일.
//  - 상자에 있는 동안은 디스크 공간이 늘지 않는다. 기한(until)이 지나도 저절로 지우지 않고, 비울지 묻는다 (설정에서 자동으로 바꿀 수 있음).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using NowKit;

namespace StoraNow
{
    public static class UndoBox
    {
        public const string Folder = "$SpaceUp.Box";
        public const int DefaultDays = 14;
        public static int Days => (int)Math.Max(1, Math.Min(365, Kit.GetNum("box.days", DefaultDays)));
        /// <summary>기한이 지난 묶음을 앱을 열 때 자동으로 비움 (기본 꺼짐: 묻는다)</summary>
        public static bool AutoEmpty => Kit.GetBool("box.auto", false);

        public sealed class Item
        {
            public int Id; public bool Dir; public string Path; public long Size, Create, Access, Write; public FileAttributes Attr;
            public DateTime WriteTime => Write <= 0 ? DateTime.MinValue : DateTime.FromFileTimeUtc(Write).ToLocalTime();
        }
        sealed class DirInfo_ { public string Path; public long Create, Access, Write; public FileAttributes Attr; }
        /// <summary>한 번에 지운 것들</summary>
        public sealed class Batch
        {
            public string Dir, Why = ""; public DateTime At, Until; public int Count; public long Size;
            public string Id => System.IO.Path.GetFileName(Dir);
            public string Drive => System.IO.Path.GetPathRoot(Dir).TrimEnd('\\');
            public bool Expired => DateTime.Now >= Until;
            internal string List => System.IO.Path.Combine(Dir, "list.tsv");
            internal string At_(int id) => System.IO.Path.Combine(Dir, "f", (id / 1000).ToString("000"), id.ToString("000000"));
        }
        /// <summary>담기 · 되돌리기 결과. Why: 못 한 까닭 → 개수</summary>
        public sealed class Result
        {
            public int Done, Renamed; public long Bytes; public readonly List<string> Batches = new List<string>();
            public readonly Dictionary<string, int> Why = new Dictionary<string, int>(); public readonly List<string> Failed = new List<string>();
            internal void Fail(string path, string why) { Why.TryGetValue(why, out int n); Why[why] = n + 1; if (Failed.Count < 1000) Failed.Add(path); }
            public int FailCount => Why.Values.Sum();
            public string WhyText => string.Join("\n", Why.OrderByDescending(x => x.Value).Select(x => "· " + I18n.F("{0}개", x.Value) + ": " + I18n.T(x.Key)));
        }
        public const string InUse = "다른 프로그램이 쓰는 중", NoRight = "권한이 없음", Other = "다른 드라이브로 이어지는 자리", Missing = "이미 없는 파일", Stray = "가는 길에 다른 곳으로 이어지는 폴더 링크가 생김",
            Cloud = "클라우드에만 있는 파일", Net = "네트워크 폴더 (상자를 만들 수 없음)", NoBox = "상자를 만들지 못함", Unknown = "Windows 가 거절함", Changed = "그새 내용이 바뀜", NoSpace = "디스크 공간이 모자람";
        static string Err(int e) => e == 32 || e == 33 ? InUse : e == 5 || e == 1314 ? NoRight : e == 17 ? Other : e == 2 || e == 3 ? Missing : e == 112 || e == 39 ? NoSpace : Unknown;

        // ── 상자 자리 ──
        static string RootOf(string volume) => Safe.TestRoot != null ? Path.Combine(Safe.TestRoot, Folder) : Path.Combine(volume, Folder);

        /// <summary>상자가 있을 수 있는 자리들 (드라이브 + 폴더에 붙인 볼륨)</summary>
        static IEnumerable<string> Roots()
        {
            if (Safe.TestRoot != null) return new[] { RootOf(null) };
            var r = new List<string>();
            foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) r.Add(Path.Combine(d.Name, Folder));
            r.AddRange(Kit.Get("box.mounts", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(x => Path.Combine(x, Folder)));
            return r.Distinct(StringComparer.OrdinalIgnoreCase).Where(p => Safe.TryStat(p, out var s) && s.IsDir && !s.IsLink);
        }

        /// <summary>상자 폴더 만들기: 나 · 관리자 · SYSTEM 만 볼 수 있게, 무엇인지 알리는 안내 파일과 함께</summary>
        static string Open(string volume)
        {
            if (Safe.TestRoot == null && (volume == null || volume.StartsWith(@"\\"))) return null;
            string root = RootOf(volume);
            Safe.Guard(root);
            if (Safe.TryStat(root, out var s)) { if (!s.IsDir || s.IsLink) return null; }
            else
            {
                try
                {
                    var ac = new DirectorySecurity(); ac.SetAccessRuleProtection(true, false);
                    using (var me = WindowsIdentity.GetCurrent())
                        foreach (var id in new IdentityReference[] { new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), me.User })
                            ac.AddAccessRule(new FileSystemAccessRule(id, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                    try { Directory.CreateDirectory(root, ac); } catch (Exception ex) when (ex is NotSupportedException || ex is PlatformNotSupportedException || ex is SystemException && !Directory.Exists(root)) { Directory.CreateDirectory(root); }
                    Safe.SetFileAttributes(Safe.Long(root), 0x2);
                }
                catch (Exception ex) { Kit.Log("되돌림 상자를 만들지 못함 " + root + ": " + ex.Message); return null; }
                if (Safe.TestRoot == null && volume.Length > 3 && !Kit.Get("box.mounts", "").Split('|').Contains(volume, StringComparer.OrdinalIgnoreCase)) Kit.Set("box.mounts", (Kit.Get("box.mounts", "") + "|" + volume).Trim('|'));
            }
            string note = Path.Combine(root, "읽어 주세요 - README.txt");
            try
            {
                if (!File.Exists(note)) File.WriteAllText(note, "SpaceUp 되돌림 상자입니다. SpaceUp 에서 지운 파일이 여기에 잠시 보관됩니다.\r\n되돌리려면 SpaceUp › 되돌림 상자 를 여세요 (명령 줄: spaceup undo).\r\nSpaceUp 없이 꺼내려면: 묶음 폴더의 list.tsv 에 번호와 원래 자리가 적혀 있고, 파일은 f 폴더에 그 번호로 들어 있습니다.\r\n이 폴더를 지우면 보관 중인 파일도 완전히 없어집니다.\r\n\r\n"
                    + "This is the SpaceUp undo box. Files you removed with SpaceUp are kept here for a while.\r\nTo bring them back, open SpaceUp › Undo box (command line: spaceup undo).\r\nWithout SpaceUp: list.tsv in each batch folder lists number and original place; the files are in the f folder under that number.\r\nDeleting this folder deletes the kept files for good.\r\n", new UTF8Encoding(true));
            }
            catch { }
            return root;
        }

        // ── 글자: 경로에 못 쓰는 '|' 로 짝 없는 서로게이트를 적어, 어떤 이름도 그대로 되살림 ──
        internal static string Esc(string s)
        {
            StringBuilder b = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i]; bool pair = char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]);
                if (pair) { b?.Append(c).Append(s[i + 1]); i++; continue; }
                if (char.IsSurrogate(c) || c < ' ') { if (b == null) b = new StringBuilder(s, 0, i, s.Length + 8); b.Append('|').Append(((int)c).ToString("X4")).Append('|'); }
                else b?.Append(c);
            }
            return b?.ToString() ?? s;
        }
        internal static string Unesc(string s)
        {
            if (s.IndexOf('|') < 0) return s;
            var b = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
                if (s[i] == '|' && i + 5 < s.Length && s[i + 5] == '|' && int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, null, out int v)) { b.Append((char)v); i += 5; }
                else b.Append(s[i]);
            return b.ToString();
        }

        // ── 담기 ──
        /// <summary>파일(또는 빈 폴더)을 상자에 담음. expect: 검사 때의 크기 · 수정 시간과 다르면 건드리지 않음 (null = 안 봄)</summary>
        public static Result Put(IEnumerable<string> paths, string why, int days, CancellationToken ct, Action<double, string> progress = null, Func<string, Stat, bool> expect = null)
        {
            var res = new Result(); var stray = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var vols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var groups = new Dictionary<string, List<Item>>(StringComparer.OrdinalIgnoreCase);
            var parents = new Dictionary<string, Dictionary<string, DirInfo_>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                ct.ThrowIfCancellationRequested();
                Safe.Guard(p);
                if (!Safe.TryStat(p, out var s)) { res.Fail(p, Missing); continue; }
                string par = Path.GetDirectoryName(p);
                if (par == null || IsBox(p)) { res.Fail(p, Unknown); continue; }
                if (!s.IsDir && Safe.IsCloud(s.Attr)) { res.Fail(p, Cloud); continue; }
                if (Safe.Strayed(p, stray) || s.IsDir && s.IsLink) { res.Fail(p, Stray); continue; }
                if (expect != null && !expect(p, s)) { res.Fail(p, Changed); continue; }
                if (!vols.TryGetValue(par, out var vol)) vols[par] = vol = Safe.Volume(par + "\\");
                if (!groups.TryGetValue(vol, out var g)) { groups[vol] = g = new List<Item>(); parents[vol] = new Dictionary<string, DirInfo_>(StringComparer.OrdinalIgnoreCase); }
                g.Add(new Item { Id = g.Count, Dir = s.IsDir, Path = p, Size = s.IsDir ? 0 : s.Size, Create = s.Create, Access = s.Access, Write = s.Write, Attr = s.Attr });
                if (!parents[vol].ContainsKey(par) && Safe.TryStat(par, out var ps)) parents[vol][par] = new DirInfo_ { Path = par, Create = ps.Create, Access = ps.Access, Write = ps.Write, Attr = ps.Attr };
                if (s.IsDir) foreach (var d in Below(p)) if (Safe.TryStat(d, out var ds)) parents[vol][d] = new DirInfo_ { Path = d, Create = ds.Create, Access = ds.Access, Write = ds.Write, Attr = ds.Attr };
            }
            int total = groups.Values.Sum(g => g.Count), done = 0;
            foreach (var kv in groups)
            {
                var items = kv.Value;
                string root = kv.Key.StartsWith(@"\\") && Safe.TestRoot == null ? null : Open(kv.Key);
                if (root == null) { foreach (var i in items) res.Fail(i.Path, kv.Key.StartsWith(@"\\") ? Net : NoBox); continue; }
                var now = DateTime.Now;
                var b = new Batch { At = now, Until = now.AddDays(days), Why = why };
                for (int n = 0; ; n++) { b.Dir = Path.Combine(root, now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + (n == 0 ? "" : "-" + n)); if (!Safe.Exists(b.Dir)) break; }
                try { WriteList(b, items, parents[kv.Key].Values); }
                catch (Exception ex)
                {
                    // 목록을 못 쓰면 아무것도 옮기지 않음 (디스크가 꽉 찼을 때)
                    Kit.Log("되돌림 상자 목록을 쓰지 못해 그대로 둠: " + ex.Message); Safe.DeleteTree(b.Dir);
                    foreach (var i in items) res.Fail(i.Path, ex is IOException && ((ex.HResult & 0xFFFF) == 112 || (ex.HResult & 0xFFFF) == 39) ? NoSpace : NoBox); continue;
                }
                int put = 0, sub = -1;
                foreach (var i in items)
                {
                    if (ct.IsCancellationRequested) break;
                    if (i.Id / 1000 != sub) { sub = i.Id / 1000; Safe.CreateDirectory(Safe.Long(Path.GetDirectoryName(b.At_(i.Id))), IntPtr.Zero); }
                    if (Safe.MoveFileEx(Safe.Long(i.Path), Safe.Long(b.At_(i.Id)), 0)) { put++; res.Done++; res.Bytes += i.Size; }
                    else res.Fail(i.Path, Err(Marshal.GetLastWin32Error()));
                    if ((++done & 31) == 0 || i.Size > 1 << 20) progress?.Invoke(done / (double)total, Path.GetFileName(i.Path));
                }
                if (put == 0) Safe.DeleteTree(b.Dir);
                else { try { File.AppendAllText(b.List, "end\t" + DateTime.UtcNow.ToFileTimeUtc() + "\n"); } catch { } res.Batches.Add(b.Dir); }
            }
            Kit.Log($"되돌림 상자에 담음: {res.Done}개 {Kit.Size(res.Bytes)}, 못 담음 {res.FailCount}개");
            return res;
        }
        static IEnumerable<string> Below(string dir) { var l = new List<string>(); FastFs.List(dir, l, null); foreach (var d in l) { yield return d; foreach (var x in Below(d)) yield return x; } }
        public static bool IsBox(string p) => p.IndexOf("\\" + Folder + "\\", StringComparison.OrdinalIgnoreCase) >= 0 || p.EndsWith("\\" + Folder, StringComparison.OrdinalIgnoreCase);

        static void WriteList(Batch b, List<Item> items, IEnumerable<DirInfo_> dirs)
        {
            Directory.CreateDirectory(Path.Combine(b.Dir, "f"));
            using (var fs = new FileStream(b.List, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false)) { NewLine = "\n" })
            {
                w.WriteLine("#SpaceUp undo box\t1");
                w.WriteLine("at\t" + b.At.ToFileTimeUtc()); w.WriteLine("until\t" + b.Until.ToFileTimeUtc()); w.WriteLine("why\t" + Esc(b.Why));
                var links = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in dirs)
                {
                    foreach (var l in Safe.LinksOn(d.Path, true)) if (links.Add(l)) w.WriteLine("link\t" + Esc(l));
                    w.WriteLine(string.Join("\t", "dir", d.Create, d.Access, d.Write, (uint)d.Attr, Esc(d.Path)));
                }
                foreach (var i in items) w.WriteLine(string.Join("\t", i.Dir ? "D" : "F", i.Id, i.Size, i.Create, i.Access, i.Write, (uint)i.Attr, Esc(i.Path)));
                w.Flush(); fs.Flush(true);
            }
        }

        // ── 보기 ──
        /// <summary>상자 안의 묶음 (최근 것부터). 크기 · 개수는 지금 상자에 남아 있는 것만</summary>
        public static List<Batch> All()
        {
            var r = new List<Batch>();
            foreach (var root in Roots())
            {
                string[] ds; try { ds = Directory.GetDirectories(root); } catch { continue; }
                foreach (var d in ds) { var b = Head(d); if (b != null) r.Add(b); }
            }
            return r.OrderByDescending(b => b.At).ToList();
        }
        static Batch Head(string dir)
        {
            var b = new Batch { Dir = dir };
            if (!Safe.TryStat(dir, out var ds) || ds.IsLink || !File.Exists(b.List)) return null;
            try
            {
                using (var r = new StreamReader(b.List, Encoding.UTF8))
                {
                    if (!(r.ReadLine() ?? "").StartsWith("#SpaceUp undo box")) return null;
                    for (string l; (l = r.ReadLine()) != null;)
                    {
                        var p = l.Split('\t');
                        if (p[0] == "at") b.At = Ft(p[1]); else if (p[0] == "until") b.Until = Ft(p[1]); else if (p[0] == "why") b.Why = Unesc(p[1]); else break;
                    }
                }
                string u = Path.Combine(dir, "until.txt");   // '더 두기' 로 바꾼 기한
                if (File.Exists(u) && long.TryParse(File.ReadAllText(u).Trim(), out var ft)) b.Until = DateTime.FromFileTimeUtc(ft).ToLocalTime();
            }
            catch { return null; }
            var subs = new List<string>(); FastFs.List(Path.Combine(dir, "f"), subs, null);
            foreach (var s in subs) { var ds2 = new List<string>(); FastFs.List(s, ds2, e => { b.Count++; b.Size += e.Size; }); b.Count += ds2.Count; }
            return b;
        }
        static DateTime Ft(string s) => DateTime.FromFileTimeUtc(long.Parse(s, CultureInfo.InvariantCulture)).ToLocalTime();

        /// <summary>묶음 안에 지금 남아 있는 것들</summary>
        public static List<Item> Items(Batch b) => Read(b, null, null, out _);
        static List<Item> Read(Batch b, List<DirInfo_> dirs, HashSet<string> links, out long end)
        {
            var r = new List<Item>(); end = 0;
            foreach (var l in File.ReadLines(b.List, Encoding.UTF8))
            {
                var p = l.Split('\t');
                if (p[0] == "link") links?.Add(Unesc(p[1]));
                else if (p[0] == "dir" && p.Length > 5) dirs?.Add(new DirInfo_ { Create = L(p[1]), Access = L(p[2]), Write = L(p[3]), Attr = (FileAttributes)uint.Parse(p[4]), Path = Unesc(p[5]) });
                else if (p[0] == "end") end = L(p[1]);
                else if ((p[0] == "F" || p[0] == "D") && p.Length > 7)
                    r.Add(new Item { Dir = p[0] == "D", Id = int.Parse(p[1]), Size = L(p[2]), Create = L(p[3]), Access = L(p[4]), Write = L(p[5]), Attr = (FileAttributes)uint.Parse(p[6]), Path = Unesc(p[7]) });
            }
            return r.Where(i => Safe.Exists(b.At_(i.Id))).ToList();
        }
        static long L(string s) => long.Parse(s, CultureInfo.InvariantCulture);
        /// <summary>상자 안에서의 실제 자리 (미리 보기용)</summary>
        public static string Inside(Batch b, Item i) => b.At_(i.Id);

        // ── 되돌리기 ──
        /// <summary>
        /// 되돌리기. only = null 이면 묶음 전체. elsewhere = null 이면 원래 자리 (폴더가 없으면 다시 만듦), 아니면 그 폴더로 꺼냄.
        /// 같은 이름이 이미 있으면 덮어쓰지 않고 이름에 '(되돌림)' 을 붙임.
        /// </summary>
        public static Result Restore(Batch b, ICollection<int> only, string elsewhere, CancellationToken ct, Action<double, string> progress = null)
        {
            Safe.Guard(b.Dir);
            var res = new Result(); var dirs = new List<DirInfo_>(); var links = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var stray = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var all = Read(b, dirs, links, out long end); var pick = all.Where(i => only == null || only.Contains(i.Id)).OrderBy(i => i.Dir ? 0 : 1).ToList();
            var info = dirs.GroupBy(d => d.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var made = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // 지운 뒤로 아무도 안 바꾼 폴더는 폴더 시간도 원래대로 (전부 되돌릴 때만)
            var calm = new List<DirInfo_>();
            if (elsewhere == null && end > 0) foreach (var d in dirs) if (Safe.TryStat(d.Path, out var s) && s.Write <= end + 20000000L) calm.Add(d);
            if (elsewhere != null)
            {
                Safe.Guard(elsewhere); Directory.CreateDirectory(elsewhere);
                bool other = !Safe.Volume(elsewhere.TrimEnd('\\') + "\\").Equals(Safe.Volume(b.Dir + "\\"), StringComparison.OrdinalIgnoreCase);
                long need = pick.Sum(i => i.Size), free = FreeFor(elsewhere);
                if (other && free >= 0 && free < need + (8 << 20)) { foreach (var i in pick) res.Fail(i.Path, NoSpace); return res; }
            }
            int n = 0;
            foreach (var i in pick)
            {
                if (ct.IsCancellationRequested) break;
                string src = b.At_(i.Id), dst = elsewhere == null ? i.Path : Path.Combine(elsewhere, Path.GetFileName(i.Path));
                Safe.Guard(dst);
                if (Safe.Strayed(dst, stray, elsewhere == null ? links : null) && (elsewhere == null || !OnlyAbove(dst, elsewhere))) { res.Fail(i.Path, Stray); continue; }
                string par = Path.GetDirectoryName(dst);
                if (!MakeDirs(par, info, made)) { res.Fail(i.Path, Err(Marshal.GetLastWin32Error())); continue; }
                if (i.Dir && Safe.TryStat(dst, out var es) && es.IsDir)
                {
                    // 그새 같은 폴더가 다시 생김: 안의 빈 폴더만 채워 넣음
                    foreach (var d in dirs.Where(d => d.Path.StartsWith(i.Path + "\\", StringComparison.OrdinalIgnoreCase))) MakeDirs(elsewhere == null ? d.Path : dst + d.Path.Substring(i.Path.Length), info, made);
                    Safe.DeleteTree(src); res.Done++; continue;
                }
                string to = dst; int err = 0; bool ok = false;
                for (int k = 1; k < 1000; k++)
                {
                    if (Safe.MoveFileEx(Safe.Long(src), Safe.Long(to), 0)) { ok = true; break; }
                    err = Marshal.GetLastWin32Error();
                    if (err == 17 && !i.Dir) { ok = CopyOut(src, ref to, out err); break; }
                    if (err != 80 && err != 183 && !(err == 5 && Safe.Exists(to))) break;
                    to = Path.Combine(par, Path.GetFileNameWithoutExtension(dst) + " (" + I18n.T("되돌림") + (k > 1 ? " " + k : "") + ")" + Path.GetExtension(dst));
                }
                if (!ok) { res.Fail(i.Path, Err(err)); continue; }
                Safe.SetAttr(to, i.Attr & ~FileAttributes.ReadOnly);
                Safe.SetTimes(to, i.Create, i.Access, i.Write);
                if ((i.Attr & FileAttributes.ReadOnly) != 0) Safe.SetAttr(to, i.Attr);
                if (to != dst) res.Renamed++;
                res.Done++; res.Bytes += i.Size;
                if ((++n & 31) == 0 || i.Size > 1 << 20) progress?.Invoke(n / (double)pick.Count, Path.GetFileName(i.Path));
            }
            bool empty = Read(b, null, null, out _).Count == 0;
            var fix = made.Where(info.ContainsKey).Select(p => info[p]).Concat(empty ? calm : new List<DirInfo_>()).Distinct().OrderByDescending(d => d.Path.Length);
            if (elsewhere == null) foreach (var d in fix) { if (made.Contains(d.Path)) Safe.SetAttr(d.Path, d.Attr); Safe.SetTimes(d.Path, d.Create, d.Access, d.Write); }
            if (empty) Safe.DeleteTree(b.Dir);
            Kit.Log($"되돌림: {res.Done}개 {Kit.Size(res.Bytes)}, 못 함 {res.FailCount}개" + (elsewhere != null ? " → " + elsewhere : ""));
            return res;
        }
        /// <summary>시험용: 옮길 곳의 남은 공간을 정함</summary>
        internal static Func<string, long> FreeTest = null;
        static long FreeFor(string dir) => FreeTest != null ? FreeTest(dir) : Safe.FreeSpace(dir);
        static bool OnlyAbove(string dst, string root) => Safe.LinksOn(dst).All(l => root.TrimEnd('\\').StartsWith(l, StringComparison.OrdinalIgnoreCase));

        static bool MakeDirs(string dir, Dictionary<string, DirInfo_> info, HashSet<string> made)
        {
            if (dir == null || Safe.TryStat(dir, out var s) && s.IsDir) return true;
            if (!MakeDirs(Path.GetDirectoryName(dir), info, made)) return false;
            if (!Safe.CreateDirectory(Safe.Long(dir), IntPtr.Zero) && Marshal.GetLastWin32Error() != 183) return false;
            made.Add(dir); return true;
        }
        /// <summary>다른 드라이브로 꺼내기: 다 복사하고 크기를 확인한 다음에만 상자에서 지움</summary>
        static bool CopyOut(string src, ref string to, out int err)
        {
            err = 0; string part = to + ".spaceup-part";
            try
            {
                Safe.TryStat(src, out var a);
                File.Copy(Safe.Long(src), Safe.Long(part), true);
                if (!Safe.TryStat(part, out var c) || c.Size != a.Size) { Safe.DeleteFile(Safe.Long(part)); err = 112; return false; }
                string dst = to;
                for (int k = 1; !Safe.MoveFileEx(Safe.Long(part), Safe.Long(to), 0); k++)
                {
                    err = Marshal.GetLastWin32Error(); if (err != 80 && err != 183 || k > 999) { Safe.DeleteFile(Safe.Long(part)); return false; }
                    to = Path.Combine(Path.GetDirectoryName(dst), Path.GetFileNameWithoutExtension(dst) + " (" + I18n.T("되돌림") + (k > 1 ? " " + k : "") + ")" + Path.GetExtension(dst));
                }
                err = 0;
                if ((a.Attr & FileAttributes.ReadOnly) != 0) Safe.SetFileAttributes(Safe.Long(src), 0x80);
                Safe.DeleteFile(Safe.Long(src)); return true;
            }
            catch (Exception ex) { err = ex.HResult & 0xFFFF; Safe.SetFileAttributes(Safe.Long(part), 0x80); Safe.DeleteFile(Safe.Long(part)); return false; }
        }

        // ── 기한 · 비우기 ──
        public static void Extend(Batch b, int days)
        {
            Safe.Guard(b.Dir);
            var from = b.Until > DateTime.Now ? b.Until : DateTime.Now;
            b.Until = from.AddDays(days);
            File.WriteAllText(Path.Combine(b.Dir, "until.txt"), b.Until.ToFileTimeUtc().ToString(CultureInfo.InvariantCulture));
        }
        /// <summary>묶음(only 를 주면 그 번호만)을 완전히 지움 (되살릴 수 없음). 비운 크기</summary>
        public static long Purge(Batch b, ICollection<int> only = null)
        {
            Safe.Guard(b.Dir);
            if (!IsBox(b.Dir) || Head(b.Dir) == null) return 0;
            long before = Head(b.Dir).Size;
            if (only != null) { foreach (int id in only) Safe.DeleteTree(b.At_(id)); } else Safe.DeleteTree(Path.Combine(b.Dir, "f"));   // 목록은 마지막에: 중간에 멈춰도 남은 파일을 되돌릴 수 있게
            var left = Head(b.Dir);
            if (left == null || left.Count == 0) Safe.DeleteTree(b.Dir);
            long freed = before - (left?.Size ?? 0);
            Kit.Log($"되돌림 상자 비움 {b.Id}: {Kit.Size(freed)}");
            return freed;
        }
    }
}
