// 큰 파일 · 안 쓰는 파일 · 중복 파일 · 안 쓰는 프로그램 찾기, 휴지통으로 보내기 / 지우기 / 하드 링크로 합치기
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using NowKit;

namespace StoraNow
{
    public sealed class DupGroup { public long Size; public string Hash; public List<FEntry> Files = new List<FEntry>(); public long Waste => Size * (Files.Count - 1); }
    public sealed class ProgramInfo { public string Name, Publisher, Version, Uninstall, QuietUninstall, Dir, Key; public long Size; public DateTime? LastUsed, Installed; public bool AllUsers; }

    public static class Finder
    {
        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static string[] UserFolders => new[] { "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music" }
            .Select(n => n == "Downloads" ? Path.Combine(Home, "Downloads") : Environment.GetFolderPath((Environment.SpecialFolder)Enum.Parse(typeof(Environment.SpecialFolder), n == "Desktop" ? "DesktopDirectory" : n == "Documents" ? "MyDocuments" : "My" + n)))
            .Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        static readonly string[] SkipDirs = { @"\Windows\WinSxS", @"\Windows\Installer", @"\System Volume Information", @"\$Recycle.Bin", @"\Windows\servicing", @"\Windows\System32\DriverStore", @"\" + UndoBox.Folder };
        public static bool Skip(string d) => SkipDirs.Any(s => d.EndsWith(s, StringComparison.OrdinalIgnoreCase) || d.IndexOf(s + "\\", StringComparison.OrdinalIgnoreCase) >= 0) || IsExcluded(d);

        // ── 제외할 폴더 (설정): 큰 파일 · 안 쓰는 파일 · 중복 · 빈 폴더 검사와 지우기 · 옮기기에서 빼는 폴더 ──
        static string _exclRaw; static string[] _excl = new string[0];
        public static string[] Exclusions
        {
            get
            {
                string raw = Kit.Get("exclude", "");
                if (raw != _exclRaw)
                {
                    _excl = raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().TrimEnd('\\')).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    _exclRaw = raw;
                }
                return _excl;
            }
        }
        public static void SetExclusions(IEnumerable<string> dirs) => Kit.Set("exclude", string.Join("|", dirs.Select(x => x.Trim().TrimEnd('\\')).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)));
        static string[] _exclNow = new string[0];
        /// <summary>검사를 시작할 때 한 번 읽어 둠 (폴더마다 설정을 읽지 않게)</summary>
        public static void LoadExclusions() => _exclNow = Exclusions;
        public static bool IsExcluded(string p)
        {
            foreach (var x in _exclNow)
                if (p.StartsWith(x, StringComparison.OrdinalIgnoreCase) && (p.Length == x.Length || p[x.Length] == '\\')) return true;
            return false;
        }
        /// <summary>제외 폴더 안의 것을 뺀 목록 (지우기 · 옮기기 직전 안전 확인)</summary>
        public static List<string> NotExcluded(IEnumerable<string> paths) { LoadExclusions(); return paths.Where(p => !IsExcluded(p)).ToList(); }

        /// <summary>큰 파일 위에서부터 top 개</summary>
        public static List<FEntry> Large(IEnumerable<string> roots, long min, int top, CancellationToken ct, Action<string> progress = null)
        {
            LoadExclusions();
            var bag = new ConcurrentBag<FEntry>();
            Safe.CloudSkipped = 0;
            FastFs.Walk(roots, e => { if (e.Size >= min && !Safe.SkipCloud(e.Attr)) bag.Add(e); }, ct, Skip, progress);
            return bag.OrderByDescending(e => e.Size).Take(top).ToList();
        }

        /// <summary>빈 폴더: 파일이 하나도 없는 폴더 (안에 빈 폴더만 있어도 빈 것). 가장 바깥 것만, 검사 범위 폴더 자체는 빼고</summary>
        public static List<(string path, int subdirs, DateTime write)> EmptyDirs(IEnumerable<string> roots, CancellationToken ct, Action<string> progress = null)
        {
            LoadExclusions();
            var res = new List<(string, int, DateTime)>();
            // 돌려줌: 이 폴더가 비었는지, 안의 폴더 수
            (bool empty, int dirs) Visit(string dir, bool isRoot)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Invoke(dir);
                var subs = new List<string>(); bool hasFile = false;
                try { FastFs.List(dir, subs, f => hasFile = true); } catch { return (false, 0); }
                if (!Directory.Exists(dir)) return (false, 0);
                var kids = new List<(string p, bool e, int d)>();
                foreach (var s in subs)
                {
                    if (SkipEmpty(s)) { hasFile = true; continue; }   // 건너뛴 폴더는 "비지 않음" 으로
                    var (e, d) = Visit(s, false);
                    kids.Add((s, e, d));
                }
                bool empty = !hasFile && kids.All(k => k.e);
                int count = kids.Sum(k => k.d + 1);
                if (!empty || isRoot)
                    foreach (var k in kids.Where(k => k.e))
                        res.Add((k.p, k.d, SafeWrite(k.p)));
                return (empty, count);
            }
            foreach (var r in roots) if (Directory.Exists(r)) Visit(r.TrimEnd('\\'), true);
            return res.OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static DateTime SafeWrite(string p) { try { return Directory.GetLastWriteTime(p); } catch { return DateTime.MinValue; } }
        static bool SkipEmpty(string d)
        {
            if (Skip(d) || d.EndsWith(@"\AppData", StringComparison.OrdinalIgnoreCase)) return true;
            var n = Path.GetFileName(d);
            if (n.StartsWith(".") || n.StartsWith("$")) return true;   // .git · .vscode · $WINDOWS.~BT 등 프로그램이 쓰는 폴더
            try { var at = File.GetAttributes(d); if ((at & (FileAttributes.System | FileAttributes.Hidden)) != 0) return true; } catch { return true; }
            return false;
        }

        static readonly string[] InstallerExt = { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".iso", ".zip", ".7z", ".rar" };
        /// <summary>오래 안 쓴 파일: 마지막 수정 · 접근이 days 보다 오래된, min 보다 큰 파일 (+ 받은 파일 폴더의 오래된 설치 파일)</summary>
        public static List<FEntry> Unused(IEnumerable<string> roots, int days, long min, CancellationToken ct, Action<string> progress = null, bool useAccess = false)
        {
            LoadExclusions();
            var cut = DateTime.Now.AddDays(-days);
            var bag = new ConcurrentBag<FEntry>();
            string dl = Path.Combine(Home, "Downloads");
            Safe.CloudSkipped = 0;
            FastFs.Walk(roots, e =>
            {
                // 접근 시간은 백신 검사 · 색인이 자주 바꾸고, 만든 시간은 복사 · 백업 복원 때 바뀌어서 믿기 어려움 → 기본은 마지막 수정 시간
                var last = e.Write;
                if (useAccess && e.Access > last) last = e.Access;
                if (last > cut) return;
                bool installer = e.Path.StartsWith(dl, StringComparison.OrdinalIgnoreCase) && InstallerExt.Any(x => e.Path.EndsWith(x, StringComparison.OrdinalIgnoreCase)) && e.Size >= 1 << 20;
                if ((e.Size >= min || installer) && !Safe.SkipCloud(e.Attr)) bag.Add(e);
            }, ct, d => Skip(d) || Path.GetFileName(d).StartsWith(".") || d.EndsWith(@"\AppData", StringComparison.OrdinalIgnoreCase), progress);
            return bag.OrderByDescending(e => e.Size).ToList();
        }

        /// <summary>중복 파일: 크기 → 앞뒤 64KB 해시 → 전체 해시 (병렬)</summary>
        public static List<DupGroup> Dupes(IEnumerable<string> roots, long min, CancellationToken ct, Action<double, string> progress = null)
        {
            LoadExclusions();
            var all = new ConcurrentBag<FEntry>();
            progress?.Invoke(0, "파일 목록 만드는 중…"); Safe.CloudSkipped = 0;
            FastFs.Walk(roots, e => { if (e.Size >= Math.Max(1, min) && (e.Attr & FileAttributes.System) == 0 && !Safe.SkipCloud(e.Attr)) all.Add(e); }, ct, Skip);
            var bySize = all.GroupBy(e => e.Size).Where(g => g.Count() > 1).ToList();
            // 같은 파일이 두 번 들어간 경우(겹치는 폴더) 제거
            var cands = bySize.Select(g => g.GroupBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Select(x => x.First()).ToList()).Where(l => l.Count > 1).ToList();
            int total = cands.Sum(l => l.Count), done = 0;
            var groups = new ConcurrentBag<DupGroup>();
            Parallel.ForEach(cands, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, list =>
            {
                long size = list[0].Size;
                var quick = list.GroupBy(e => Hash(e.Path, size, true)).Where(g => g.Key != null && g.Count() > 1);
                foreach (var q in quick)
                {
                    var full = size <= 128 * 1024 ? new[] { q } as IEnumerable<IGrouping<string, FEntry>> : q.GroupBy(e => Hash(e.Path, size, false)).Where(g => g.Key != null);
                    foreach (var fg in full)
                        if (fg.Count() > 1) groups.Add(new DupGroup { Size = size, Hash = fg.Key, Files = fg.OrderBy(e => e.Create).ToList() });
                }
                int d = Interlocked.Add(ref done, list.Count);
                progress?.Invoke(d / (double)Math.Max(1, total), "비교 중… " + d + " / " + total);
            });
            return groups.OrderByDescending(g => g.Waste).ToList();
        }

        static string Hash(string path, long size, bool quick)
        {
            try
            {
                using (var md5 = MD5.Create())
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                {
                    if (!quick) return BitConverter.ToString(md5.ComputeHash(fs));
                    var buf = new byte[65536];
                    int n = fs.Read(buf, 0, buf.Length);
                    md5.TransformBlock(buf, 0, n, null, 0);
                    if (size > 131072) { fs.Seek(-65536, SeekOrigin.End); n = fs.Read(buf, 0, buf.Length); }
                    else n = 0;
                    md5.TransformFinalBlock(buf, 0, n);
                    return BitConverter.ToString(md5.Hash);
                }
            }
            catch { return null; }
        }

        // ── 지우기 ──
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateHardLink(string link, string target, IntPtr sa);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint wFunc; public IntPtr pFrom; public IntPtr pTo; public ushort fFlags; public int fAnyOperationsAborted; public IntPtr hNameMappings; public IntPtr lpszProgressTitle; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        /// <summary>휴지통으로 (되살릴 수 있음). 보낸 수</summary>
        public static int Recycle(IEnumerable<string> paths)
        {
            int ok = 0;
            if (Safe.TestRoot != null) throw new InvalidOperationException("시험 중에는 휴지통을 쓰지 않음");
            foreach (var chunk in paths.Select((p, i) => (p, i)).GroupBy(x => x.i / 200, x => x.p).Select(g => g.ToList()))
            {
                // pFrom: 이중 널로 끝나는 경로 목록 (긴 경로 접두사는 셸이 받지 않으므로 그대로)
                IntPtr from = Marshal.StringToHGlobalUni(string.Join("\0", chunk) + "\0\0");
                try
                {
                    var op = new SHFILEOPSTRUCT { wFunc = 3 /*DELETE*/, pFrom = from, fFlags = 0x0040 | 0x0010 | 0x0400 | 0x0004 | 0x4000 /*ALLOWUNDO|NOCONFIRMATION|NOERRORUI|SILENT|WANTNUKEWARNING: 휴지통에 안 들어가 바로 지워질 파일이면 Windows 가 먼저 물음*/ };
                    SHFileOperation(ref op);
                }
                finally { Marshal.FreeHGlobal(from); }
                ok += chunk.Count(p => !File.Exists(p));
            }
            return ok;
        }
        /// <summary>바로 삭제 (되살릴 수 없음). 지운 수</summary>
        public static int Delete(IEnumerable<string> paths)
        {
            int ok = 0; var stray = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths)
            {
                Safe.Guard(p);
                if (!Safe.TryStat(p, out var st) || st.IsDir || Safe.IsCloud(st.Attr) || Safe.Strayed(p, stray)) continue;
                if ((st.Attr & FileAttributes.ReadOnly) != 0) Safe.SetAttr(p, st.Attr & ~FileAttributes.ReadOnly);
                if (Safe.DeleteFile(Safe.Long(p))) ok++;
            }
            return ok;
        }
        /// <summary>검사한 뒤로 크기 · 수정 시간이 그대로인가 (그새 바뀐 파일은 더 이상 같은 파일이 아닐 수 있음)</summary>
        public static bool Same(FEntry f) => Safe.TryStat(f.Path, out var s) && !s.IsDir && s.Size == f.Size && Math.Abs((s.WriteTime - f.Write).TotalSeconds) < 1;
        /// <summary>others 를 keep 의 하드 링크로 바꿈 (같은 볼륨만). 바꾼 수</summary>
        public static int HardLink(string keep, IEnumerable<string> others)
        {
            int done = 0;
            foreach (var o in others)
            {
                if (!string.Equals(Path.GetPathRoot(o), Path.GetPathRoot(keep), StringComparison.OrdinalIgnoreCase)) continue;
                string tmp = o + ".spaceup-tmp"; Safe.Guard(o);
                try
                {
                    File.Move(o, tmp);
                    if (!CreateHardLink(o, keep, IntPtr.Zero)) { File.Move(tmp, o); continue; }
                    File.Delete(tmp); done++;
                }
                catch { try { if (!File.Exists(o) && File.Exists(tmp)) File.Move(tmp, o); } catch { } }
            }
            return done;
        }

        /// <summary>파일을 dest 폴더로 옮김 (같은 이름이 있으면 " (2)" 를 붙임, 다른 드라이브도 됨). (옮긴 수, 옮긴 크기, 실패 수)</summary>
        public static (int moved, long bytes, int failed) Move(IList<FEntry> files, string dest, CancellationToken ct, Action<double, string> progress = null)
        {
            Directory.CreateDirectory(dest);
            int moved = 0, failed = 0; long bytes = 0;
            for (int i = 0; i < files.Count; i++)
            {
                if (ct.IsCancellationRequested) break;
                var f = files[i];
                progress?.Invoke(i / (double)files.Count, Path.GetFileName(f.Path));
                if (string.Equals(Path.GetDirectoryName(f.Path), dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                Safe.Guard(f.Path); Safe.Guard(dest);
                try { File.Move(f.Path, Unique(Path.Combine(dest, Path.GetFileName(f.Path)))); moved++; bytes += f.Size; }
                catch (Exception ex) { failed++; Kit.Log("옮기기 실패 " + f.Path + ": " + ex.Message); }
            }
            return (moved, bytes, failed);
        }
        static string Unique(string p)
        {
            if (!File.Exists(p) && !Directory.Exists(p)) return p;
            string d = Path.GetDirectoryName(p), n = Path.GetFileNameWithoutExtension(p), x = Path.GetExtension(p);
            for (int i = 2; ; i++) { var c = Path.Combine(d, n + " (" + i + ")" + x); if (!File.Exists(c) && !Directory.Exists(c)) return c; }
        }

        // ── 파일 종류 (목록 거르기) ──
        public static readonly (string name, string[] exts)[] Kinds =
        {
            ("모든 종류", null),
            ("동영상", new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".ts", ".mts", ".m2ts", ".mpg", ".mpeg", ".3gp" }),
            ("사진 · 그림", new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".heif", ".raw", ".cr2", ".cr3", ".nef", ".arw", ".dng", ".psd", ".svg", ".ico" }),
            ("음악 · 소리", new[] { ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma", ".opus", ".aiff" }),
            ("압축 · 디스크 이미지", new[] { ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz", ".zst", ".iso", ".img", ".vhd", ".vhdx", ".vmdk", ".dmg", ".wim", ".esd" }),
            ("설치 파일", new[] { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".apk", ".xapk" }),
            ("문서", new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".hwp", ".hwpx", ".txt", ".rtf", ".odt", ".csv", ".epub" }),
            ("기타", new string[0]),
        };
        public static bool OfKind(string path, int kind)
        {
            if (kind <= 0 || kind >= Kinds.Length) return true;
            string ext = Path.GetExtension(path);
            if (kind == Kinds.Length - 1) return !Kinds.Skip(1).Take(Kinds.Length - 2).Any(k => k.exts.Contains(ext, StringComparer.OrdinalIgnoreCase));
            return Kinds[kind].exts.Contains(ext, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>CSV 한 칸 (따옴표 · 쉼표 처리)</summary>
        public static string Csv(object v) { var s = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? ""; return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }

        // ── 설치된 프로그램 (크기 · 마지막 사용 추정) ──
        public static List<ProgramInfo> Programs()
        {
            var list = new Dictionary<string, ProgramInfo>(StringComparer.OrdinalIgnoreCase);
            var prefetch = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var pf in Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch"), "*.pf"))
                {
                    string n = Path.GetFileNameWithoutExtension(pf); int dash = n.LastIndexOf('-'); if (dash > 0) n = n.Substring(0, dash);
                    var t = File.GetLastWriteTime(pf);
                    if (!prefetch.TryGetValue(n, out var o) || t > o) prefetch[n] = t;
                }
            }
            catch { }
            foreach (var (hive, view, all) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64, true), (RegistryHive.LocalMachine, RegistryView.Registry32, true), (RegistryHive.CurrentUser, RegistryView.Default, false) })
            {
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(hive, view))
                    using (var u = b.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (u == null) continue;
                        foreach (var kn in u.GetSubKeyNames())
                            using (var k = u.OpenSubKey(kn))
                            {
                                string name = k?.GetValue("DisplayName") as string;
                                if (string.IsNullOrWhiteSpace(name) || (k.GetValue("SystemComponent") is int sc && sc == 1) || k.GetValue("ParentKeyName") != null) continue;
                                string un = k.GetValue("UninstallString") as string;
                                if (un == null) continue;
                                var p = new ProgramInfo { Name = name, Key = kn, Publisher = k.GetValue("Publisher") as string, Version = k.GetValue("DisplayVersion") as string, Uninstall = un, QuietUninstall = k.GetValue("QuietUninstallString") as string, AllUsers = all };
                                p.Dir = (k.GetValue("InstallLocation") as string ?? "").Trim('"');
                                if (p.Dir.Length == 0) { string ic = (k.GetValue("DisplayIcon") as string ?? "").Split(',')[0].Trim('"'); if (ic.Length > 0 && ic.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p.Dir = Path.GetDirectoryName(ic); }
                                if (k.GetValue("EstimatedSize") is int es) p.Size = es * 1024L;
                                if (k.GetValue("InstallDate") is string id && id.Length == 8 && DateTime.TryParseExact(id, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var idt)) p.Installed = idt;
                                // 마지막 사용: 설치 폴더 안 exe 이름이 프리페치에 있으면 그 시간
                                try
                                {
                                    if (p.Dir.Length > 3 && Directory.Exists(p.Dir))
                                        foreach (var exe in Directory.EnumerateFiles(p.Dir, "*.exe", SearchOption.TopDirectoryOnly).Take(40))
                                            if (prefetch.TryGetValue(Path.GetFileName(exe), out var t) && (p.LastUsed == null || t > p.LastUsed)) p.LastUsed = t;
                                }
                                catch { }
                                if (!list.ContainsKey(name)) list[name] = p;
                            }
                    }
                }
                catch { }
            }
            return list.Values.OrderByDescending(p => p.Size).ToList();
        }

        public static void Uninstall(ProgramInfo p) => Kit.Run("cmd.exe", "/c \"" + p.Uninstall + "\"", 3600000);
    }
}
