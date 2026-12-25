// 찌꺼기 종류: 어디를 · 얼마나 오래된 것을 · 기본으로 고를지. 검사(크기 계산)와 정리(지우기).
// 안전 기본값: 다시 만들어지는 캐시 · 임시 파일만 기본 선택. 메모리 덤프 · Windows.old · 개발 캐시는 직접 골라야 함.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NowKit;

namespace StoraNow
{
    public sealed class JunkCat
    {
        public string Id, Name, Desc, Group;
        public bool Default, NeedsAdmin, Special;
        public double MinAgeDays;
        public Func<IEnumerable<string>> Dirs = () => new string[0];
        public Func<IEnumerable<string>> Files = () => new string[0];
        public Func<FEntry, bool> Filter;
        // 검사 결과
        public long Size; public int Count; public List<string> Items = new List<string>();
        public string Note;
    }

    public static class Junk
    {
        static string E(string v) => Environment.ExpandEnvironmentVariables(v);
        // 시험 폴더(Safe.TestRoot)가 정해져 있으면 모든 위치가 그 안의 가짜 폴더
        static string At(Environment.SpecialFolder f, string test) => Safe.TestRoot != null ? Path.Combine(Safe.TestRoot, test) : Environment.GetFolderPath(f);
        static string LA => At(Environment.SpecialFolder.LocalApplicationData, @"Users\tester\AppData\Local");
        static string RA => At(Environment.SpecialFolder.ApplicationData, @"Users\tester\AppData\Roaming");
        static string PD => At(Environment.SpecialFolder.CommonApplicationData, "ProgramData");
        static string Win => At(Environment.SpecialFolder.Windows, "Windows");
        static string Me => At(Environment.SpecialFolder.UserProfile, @"Users\tester");

        /// <summary>모든 사용자 프로필의 로컬 앱 데이터 (관리자일 때) — 아니면 나만</summary>
        static IEnumerable<string> Profiles(string sub, bool roaming = false)
        {
            var mine = Path.Combine(roaming ? RA : LA, sub);
            if (!Kit.IsAdmin || Safe.TestRoot != null) { yield return mine; yield break; }
            string users = Path.GetDirectoryName(Me);
            string[] ps; try { ps = Directory.GetDirectories(users); } catch { ps = new string[0]; }
            foreach (var p in ps)
            {
                string n = Path.GetFileName(p);
                if (n.Equals("Public", StringComparison.OrdinalIgnoreCase) || n.Equals("Default", StringComparison.OrdinalIgnoreCase) || n.Equals("All Users", StringComparison.OrdinalIgnoreCase)) continue;
                yield return Path.Combine(p, "AppData", roaming ? "Roaming" : "Local", sub);
            }
        }

        static IEnumerable<string> Glob(string root, string pattern, bool dirs)
        {
            try { return Directory.Exists(root) ? (dirs ? Directory.GetDirectories(root, pattern) : Directory.GetFiles(root, pattern)) : new string[0]; } catch { return new string[0]; }
        }

        static readonly string[] Chromium = { @"Google\Chrome", @"Microsoft\Edge", @"BraveSoftware\Brave-Browser", @"Naver\Naver Whale", @"Vivaldi", @"Chromium" };
        static readonly string[] CacheSubs = { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", @"Service Worker\ScriptCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache" };

        static IEnumerable<string> BrowserCaches()
        {
            foreach (var b in Chromium)
                foreach (var ud in Profiles(Path.Combine(b, "User Data")))
                    foreach (var prof in Glob(ud, "*", true).Where(p => { var n = Path.GetFileName(p); return n == "Default" || n.StartsWith("Profile ") || n == "Guest Profile"; }))
                        foreach (var c in CacheSubs) yield return Path.Combine(prof, c);
            foreach (var ud in Profiles(@"Opera Software")) foreach (var o in Glob(ud, "Opera*", true)) foreach (var c in CacheSubs) yield return Path.Combine(o, c);
            foreach (var ff in Profiles(@"Mozilla\Firefox\Profiles")) foreach (var p in Glob(ff, "*", true)) { yield return Path.Combine(p, "cache2"); yield return Path.Combine(p, "startupCache"); }
        }

        static IEnumerable<string> AppCaches()
        {
            foreach (var app in new[] { "discord", "Slack", @"Microsoft\Teams", "Code", "Notion", "Spotify\\Data" })
                foreach (var r in Profiles(app, true))
                    foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage", "CachedData", "CachedExtensionVSIXs" }) yield return Path.Combine(r, c);
            foreach (var r in Profiles(@"Spotify\Storage")) yield return r;
            foreach (var r in Profiles(@"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default")) foreach (var c in CacheSubs) yield return Path.Combine(r, c);
        }

        public static List<JunkCat> All() => new List<JunkCat>
        {
            new JunkCat { Id = "temp", Group = "Windows", Name = "임시 파일 (사용자)", Desc = "%TEMP% 의 하루 넘은 파일", Default = true, MinAgeDays = 1, Dirs = () => Profiles("Temp") },
            new JunkCat { Id = "wintemp", Group = "Windows", Name = "임시 파일 (Windows)", Desc = @"C:\Windows\Temp 의 하루 넘은 파일", Default = true, MinAgeDays = 1, NeedsAdmin = true, Dirs = () => new[] { Path.Combine(Win, "Temp") } },
            new JunkCat { Id = "recycle", Group = "Windows", Name = "휴지통", Desc = "모든 드라이브의 휴지통 비우기", Default = false, Special = true },
            new JunkCat { Id = "thumbs", Group = "Windows", Name = "썸네일 캐시", Desc = "탐색기 미리보기 그림 캐시 (다시 만들어짐, 사용 중인 파일은 건너뜀)", Default = true, Files = () => Profiles(@"Microsoft\Windows\Explorer").SelectMany(d => Glob(d, "thumbcache_*.db", false).Concat(Glob(d, "iconcache_*.db", false))) },
            new JunkCat { Id = "wu", Group = "Windows", Name = "Windows 업데이트 받은 파일", Desc = @"SoftwareDistribution\Download — 설치를 마친 업데이트 파일", Default = true, NeedsAdmin = true, MinAgeDays = 3, Dirs = () => new[] { Path.Combine(Win, @"SoftwareDistribution\Download") } },
            new JunkCat { Id = "do", Group = "Windows", Name = "배달 최적화 캐시", Desc = "다른 PC 와 업데이트를 나누려고 둔 파일", Default = true, NeedsAdmin = true, Dirs = () => new[] { Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"), Path.Combine(Win, @"SoftwareDistribution\DeliveryOptimization") } },
            new JunkCat { Id = "wer", Group = "Windows", Name = "오류 보고서", Desc = "Windows 오류 보고(WER) 기록 · 대기열", Default = true, Dirs = () => new[] { Path.Combine(PD, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(PD, @"Microsoft\Windows\WER\ReportQueue"), Path.Combine(PD, @"Microsoft\Windows\WER\Temp") }.Concat(Profiles(@"Microsoft\Windows\WER")) },
            new JunkCat { Id = "logs", Group = "Windows", Name = "오래된 Windows 기록", Desc = @"Windows\Logs · Panther · CBS 의 7일 넘은 .log/.etl/.cab", Default = true, NeedsAdmin = true, MinAgeDays = 7, Dirs = () => new[] { Path.Combine(Win, "Logs"), Path.Combine(Win, @"Panther"), Path.Combine(Win, @"System32\LogFiles\WMI\RtBackup") }, Filter = e => e.Path.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith(".etl", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith(".cab", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith(".old", StringComparison.OrdinalIgnoreCase) },
            new JunkCat { Id = "dumps", Group = "덤프", Name = "메모리 · 크래시 덤프", Desc = "MEMORY.DMP · Minidump · LiveKernelReports · 앱 CrashDumps — 문제 분석에 쓰지 않는다면 필요 없음", Default = false, NeedsAdmin = true, Dirs = () => new[] { Path.Combine(Win, "Minidump"), Path.Combine(Win, "LiveKernelReports") }.Concat(Profiles("CrashDumps")), Files = () => new[] { Path.Combine(Win, "MEMORY.DMP") }, Filter = e => e.Path.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith(".mdmp", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith(".hdmp", StringComparison.OrdinalIgnoreCase) },
            new JunkCat { Id = "browser", Group = "앱 캐시", Name = "브라우저 캐시", Desc = "Chrome · Edge · Brave · Whale · Opera · Vivaldi · Firefox 의 캐시 (로그인 · 방문 기록은 그대로)", Default = true, Dirs = BrowserCaches },
            new JunkCat { Id = "apps", Group = "앱 캐시", Name = "앱 캐시", Desc = "Discord · Slack · Teams · VS Code · Notion · Spotify 의 캐시", Default = true, Dirs = AppCaches },
            new JunkCat { Id = "shader", Group = "앱 캐시", Name = "그래픽 셰이더 캐시", Desc = "DirectX · NVIDIA · AMD · Intel 셰이더 캐시 (게임 첫 실행이 잠깐 느려질 수 있음)", Default = false, Dirs = () => Profiles("D3DSCache").Concat(Profiles(@"NVIDIA\DXCache")).Concat(Profiles(@"NVIDIA\GLCache")).Concat(Profiles(@"AMD\DxCache")).Concat(Profiles(@"AMD\DxcCache")).Concat(Profiles(@"AMD\VkCache")).Concat(Profiles(@"Intel\ShaderCache")).Concat(new[] { Path.Combine(PD, @"NVIDIA Corporation\NV_Cache") }) },
            new JunkCat { Id = "dev", Group = "개발", Name = "개발 도구 캐시", Desc = "npm · pip · NuGet http · yarn · Gradle 받은 파일 캐시 (다시 받아짐)", Default = false, Dirs = () => Profiles("npm-cache").Concat(Profiles(@"pip\Cache")).Concat(Profiles(@"NuGet\v3-cache")).Concat(Profiles(@"Yarn\Cache")).Concat(new[] { Path.Combine(Me, @".gradle\caches") }) },
            new JunkCat { Id = "winold", Group = "덤프", Name = "이전 Windows 설치 (Windows.old)", Desc = "Windows 업그레이드 전 설치본 — 지우면 이전 버전으로 되돌릴 수 없음", Default = false, NeedsAdmin = true, Special = true, Dirs = () => new[] { Path.Combine(Path.GetDirectoryName(Win), "Windows.old") } },
        };

        // ── 휴지통 ──
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, int flags);

        public static void Scan(JunkCat c, CancellationToken ct)
        {
            c.Size = 0; c.Count = 0; c.Items.Clear(); c.Note = null;
            if (c.Id == "recycle")
            {
                if (Safe.TestRoot != null) return;
                var q = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                if (SHQueryRecycleBin(null, ref q) == 0) { c.Size = q.i64Size; c.Count = (int)q.i64NumItems; }
                return;
            }
            if (c.NeedsAdmin && !Kit.IsAdmin) c.Note = "관리자 권한이 없어 일부만 검사";
            var cut = DateTime.Now.AddDays(-c.MinAgeDays);
            var items = new System.Collections.Concurrent.ConcurrentBag<string>();
            long size = 0; int count = 0;
            foreach (var f in c.Files())
                try { if (File.Exists(f)) { var fi = new FileInfo(f); if (c.MinAgeDays <= 0 || fi.LastWriteTime < cut) { size += fi.Length; count++; items.Add(f); } } } catch { }
            var dirs = c.Dirs().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            FastFs.Walk(dirs, e =>
            {
                if (c.MinAgeDays > 0 && e.Write > cut) return;
                if (c.Filter != null && !c.Filter(e)) return;
                if (Safe.IsCloud(e.Attr)) return;
                Interlocked.Add(ref size, e.Size); Interlocked.Increment(ref count); items.Add(e.Path);
            }, ct);
            c.Size = size; c.Count = count; c.Items = items.ToList();
            if (c.Id == "winold") { c.Items = dirs; }
        }

        /// <summary>되돌림 상자에 담을 수 없는 항목 (휴지통 비우기 · Windows.old)</summary>
        public static bool Boxable(JunkCat c) => !c.Special;

        /// <summary>정리. 지운 크기 · 건너뛴 개수(사용 중 · 권한 없음). box = 지우지 않고 되돌림 상자에 담음</summary>
        public static (long freed, int skipped) Clean(JunkCat c, CancellationToken ct, Action<string> progress = null, bool box = false)
        {
            if (c.Special && Safe.TestRoot != null) throw new InvalidOperationException("시험 중에는 할 수 없음: " + c.Id);
            if (c.Id == "recycle")
            {
                long before = c.Size;
                SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
                return (before, 0);
            }
            if (c.Id == "winold") return CleanWindowsOld(c);
            // 검사한 뒤에 다시 쓰인 파일은 건드리지 않음 (나이 기준이 있는 항목)
            long cut = c.MinAgeDays > 0 ? DateTime.Now.AddDays(-c.MinAgeDays).ToFileTimeUtc() : long.MaxValue;
            if (box)
            {
                // 비게 된 폴더는 그대로 둠: 되돌릴 때 폴더 권한까지 원래 그대로이게
                var r = UndoBox.Put(c.Items, I18n.T("정크 정리") + " · " + I18n.T(c.Name), UndoBox.Days, ct, (p, m) => progress?.Invoke(m), (p, s) => s.Write <= cut);
                return (r.Bytes, r.FailCount);
            }
            long freed = 0; int skipped = 0; var stray = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in c.Items)
            {
                if (ct.IsCancellationRequested) break;
                Safe.Guard(f);
                if (!Safe.TryStat(f, out var s) || s.IsDir || s.Write > cut || Safe.IsCloud(s.Attr) || Safe.Strayed(f, stray)) { skipped++; continue; }
                if ((s.Attr & FileAttributes.ReadOnly) != 0) Safe.SetAttr(f, s.Attr & ~FileAttributes.ReadOnly);
                if (Safe.DeleteFile(Safe.Long(f))) freed += s.Size; else skipped++;
            }
            // 비게 된 하위 폴더 정리 (폴더 자체는 남김)
            foreach (var d in c.Dirs().Where(Directory.Exists)) RemoveEmptyChildren(d);
            Kit.Log($"정리 {c.Id}: {Kit.Size(freed)} 지움, {skipped}개 건너뜀");
            return (freed, skipped);
        }

        static void RemoveEmptyChildren(string dir)
        {
            try
            {
                foreach (var s in Directory.GetDirectories(dir))
                {
                    if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue;
                    RemoveEmptyChildren(s);
                    try { if (!Directory.EnumerateFileSystemEntries(s).Any()) Directory.Delete(s); } catch { }
                }
            }
            catch { }
        }

        static (long, int) CleanWindowsOld(JunkCat c)
        {
            if (!Kit.IsAdmin) return (0, 1);
            string d = c.Dirs().First();
            if (!Directory.Exists(d)) return (0, 0);
            long before = c.Size;
            Kit.Run("takeown.exe", "/F " + Kit.Quote(d) + " /R /A /D Y", 1800000);
            Kit.Run("icacls.exe", Kit.Quote(d) + " /grant *S-1-5-32-544:F /T /C /Q", 1800000);
            Kit.Run("cmd.exe", "/c rd /s /q " + Kit.Quote(d), 1800000);
            return Directory.Exists(d) ? (before - FastFs.DirSize(d, CancellationToken.None).size, 1) : (before, 0);
        }

        /// <summary>Windows 구성 요소 저장소 정리 (DISM StartComponentCleanup) — 오래 걸림</summary>
        public static int ComponentCleanup(out string output) => Kit.Run("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup", out output, 3600000);
    }
}
