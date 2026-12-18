// 실험실 (Labs): 기본 꺼짐. 켜야만 메뉴 · 버튼이 생기고, 꺼져 있으면 앱 동작에 영향이 없다.
//  - similar  : 비슷한 사진 찾기 (dHash — 크기 · 압축만 다른 사진도 묶음)
//  - compress : 폴더 NTFS 압축 (compact.exe) — 파일을 지우지 않고 디스크 공간만 줄임
//  - sysfiles : 시스템 큰 파일 (최대 절전 · 페이지 · 스왑 파일 · 복원 지점) 보기, 최대 절전 끄기
//  - autoscan : 앱을 열면 정크를 미리 검사
//  - diskhealth : 디스크 상태 (SSD/HDD · 건강 · 온도 · 수명) 읽기 전용
//  - 시스템 튜닝 (SysLabs): Windows 저장소 설정을 바꿈. 켤 때 원래 값을 settings.json 에 저장하고, 끄면 정확히 그대로 되돌림.
//      lastaccess   : NTFS 마지막 접근 시간 기록 끄기 (HKLM … FileSystem\NtfsDisableLastAccessUpdate)
//      ntfsmem      : NTFS 메타데이터 캐시 늘리기 (HKLM … FileSystem\NtfsMemoryUsage)
//      storagesense : 저장 공간 센스로 임시 파일만 자동 정리 (HKCU … StorageSense\Parameters\StoragePolicy)
//    되돌리기 경로: 칸 끄기 · 설정 › 실험실 › 모두 되돌리기 · CLI `storanow labs revert` · 제거 때 `--labs-revert` (setup.ini cleanup.exec)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using NowKit;

namespace StoraNow
{
    public static class Labs
    {
        public static bool On(string name) => Kit.GetBool("lab." + name, false);

        // ── 비슷한 사진 ──
        static readonly string[] ImgExt = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp" };
        public static bool IsImage(string p) => ImgExt.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase);

        /// <summary>차이 해시(dHash 64비트): 9x8 로 줄인 회색 그림에서 옆 칸보다 밝으면 1. 못 읽으면 null</summary>
        public static ulong? DHash(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var img = Image.FromStream(fs, false, false))
                using (var bmp = new Bitmap(9, 8, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(img, new Rectangle(0, 0, 9, 8));
                    }
                    var px = new int[72];
                    for (int y = 0; y < 8; y++) for (int x = 0; x < 9; x++) { var c = bmp.GetPixel(x, y); px[y * 9 + x] = c.R * 299 + c.G * 587 + c.B * 114; }
                    ulong h = 0; int bit = 0;
                    for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++, bit++) if (px[y * 9 + x] > px[y * 9 + x + 1]) h |= 1UL << bit;
                    return h;
                }
            }
            catch { return null; }
        }

        static int Bits(ulong v) { int n = 0; while (v != 0) { v &= v - 1; n++; } return n; }

        /// <summary>비슷한 사진 묶음. dist: 64비트 중 다른 비트 수 허용치 (0~12, 기본 6)</summary>
        public static List<DupGroup> Similar(IEnumerable<string> roots, int dist, CancellationToken ct, Action<double, string> progress = null)
        {
            Finder.LoadExclusions();
            progress?.Invoke(0, "사진 목록 만드는 중…");
            var all = new ConcurrentBag<FEntry>();
            FastFs.Walk(roots, e => { if (e.Size >= 8 << 10 && e.Size <= 80L << 20 && IsImage(e.Path) && (e.Attr & (FileAttributes.System | FileAttributes.Offline)) == 0) all.Add(e); }, ct, d => Finder.Skip(d) || d.EndsWith(@"\AppData", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(d).StartsWith("."));
            var files = all.GroupBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Take(30000).ToList();
            var hashes = new ulong?[files.Count]; int done = 0;
            Parallel.For(0, files.Count, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, i =>
            {
                hashes[i] = DHash(files[i].Path);
                int d = Interlocked.Increment(ref done);
                if ((d & 31) == 0) progress?.Invoke(d / (double)Math.Max(1, files.Count) * 0.9, I18n.F("사진 {0} / {1}", d, files.Count));
            });
            // 한 가지 색으로 칠한 그림(해시가 0 또는 모두 1)은 서로 다 닮아 보이므로 뺌
            var idx = Enumerable.Range(0, files.Count).Where(i => hashes[i].HasValue && hashes[i].Value != 0 && hashes[i].Value != ulong.MaxValue).ToList();
            var parent = idx.ToDictionary(i => i, i => i);
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            dist = Math.Max(0, Math.Min(12, dist));
            for (int a = 0; a < idx.Count; a++)
            {
                if ((a & 255) == 0) { ct.ThrowIfCancellationRequested(); progress?.Invoke(0.9 + 0.1 * a / Math.Max(1, idx.Count), "비교 중…"); }
                ulong ha = hashes[idx[a]].Value;
                for (int b = a + 1; b < idx.Count; b++)
                    if (Bits(ha ^ hashes[idx[b]].Value) <= dist) { int ra = Find(idx[a]), rb = Find(idx[b]); if (ra != rb) parent[rb] = ra; }
            }
            return idx.GroupBy(Find).Where(g => g.Count() > 1)
                .Select(g => { var fs = g.Select(i => files[i]).OrderByDescending(f => f.Size).ToList(); return new DupGroup { Size = fs[0].Size, Hash = "similar", Files = fs }; })
                .OrderByDescending(g => g.Files.Skip(1).Sum(f => f.Size)).ToList();
        }

        // ── NTFS 압축 ──
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetCompressedFileSizeW(string name, out uint high);

        /// <summary>폴더 안 파일들이 디스크에서 실제로 차지하는 크기 (압축 · 스파스 반영)</summary>
        public static long OnDisk(string dir, CancellationToken ct)
        {
            long sum = 0;
            FastFs.Walk(new[] { dir }, e =>
            {
                string p = e.Path.Length >= 248 && !e.Path.StartsWith(@"\\") ? @"\\?\" + e.Path : e.Path;
                uint lo = GetCompressedFileSizeW(p, out uint hi);
                long v = lo == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0 ? e.Size : ((long)hi << 32) | lo;
                Interlocked.Add(ref sum, v);
            }, ct);
            return sum;
        }

        /// <summary>압축하면 안 되는 곳 (Windows · 드라이브 맨 위 · 프로그램 폴더 바로 위)</summary>
        public static string CompressBlocked(string dir)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
            if (Path.GetPathRoot(dir).TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase)) return "드라이브 전체는 압축할 수 없습니다. 그 안의 폴더를 고르세요.";
            if (dir.StartsWith(win, StringComparison.OrdinalIgnoreCase) && (dir.Length == win.Length || dir[win.Length] == '\\')) return "Windows 폴더는 압축할 수 없습니다.";
            foreach (var sf in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.CommonApplicationData })
            {
                string p = Environment.GetFolderPath(sf).TrimEnd('\\');
                if (p.Length > 0 && p.Equals(dir, StringComparison.OrdinalIgnoreCase)) return "이 폴더 전체는 압축할 수 없습니다. 그 안의 폴더를 고르세요.";
            }
            if (!Directory.Exists(dir)) return "폴더가 없습니다.";
            try { if (!new DriveInfo(Path.GetPathRoot(dir)).DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase)) return "NTFS 드라이브에서만 압축할 수 있습니다."; } catch { }
            return null;
        }

        /// <summary>compact.exe 로 압축 (lzx: 실행 파일 · 게임처럼 잘 안 바뀌는 파일에 강한 압축) 또는 풀기. 디스크 크기 (전, 후)</summary>
        public static (long before, long after, int code) Compress(string dir, bool lzx, bool undo, CancellationToken ct)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            long before = OnDisk(dir, ct);
            string s = "/s:" + Kit.Quote(dir) + " /a /i /q";
            int code;
            if (undo)
            {
                Kit.Run("compact.exe", "/u /exe " + s, 4 * 3600000);   // LZX 등 실행 파일 방식 압축 풀기
                code = Kit.Run("compact.exe", "/u " + s, 4 * 3600000);  // 보통 NTFS 압축 풀기
            }
            else code = Kit.Run("compact.exe", (lzx ? "/c /exe:lzx " : "/c ") + s, 4 * 3600000);
            long after = OnDisk(dir, ct);
            Kit.Log($"compact {(undo ? "undo" : lzx ? "lzx" : "ntfs")} {dir}: {Kit.Size(before)} → {Kit.Size(after)} (code {code})");
            return (before, after, code);
        }

        // ── 시스템 큰 파일 ──
        public sealed class SysFile { public string Id, Name, Desc, Path; public long Size; public bool Exists; }

        public static List<SysFile> SystemFiles()
        {
            var res = new List<SysFile>();
            string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            var top = new Dictionary<string, FEntry>(StringComparer.OrdinalIgnoreCase);
            try { FastFs.List(root, null, e => top[Path.GetFileName(e.Path)] = e); } catch { }
            foreach (var (id, file, name, desc) in new[]
            {
                ("hiberfil", "hiberfil.sys", "최대 절전 파일", "최대 절전 · 빠른 시작에 쓰는 메모리 사본. 최대 절전을 끄면 사라집니다."),
                ("pagefile", "pagefile.sys", "페이지 파일", "모자란 메모리를 디스크로 대신 씁니다. 줄이려면 '가상 메모리' 설정에서 크기를 바꿉니다."),
                ("swapfile", "swapfile.sys", "스왑 파일", "스토어 앱이 쓰는 작은 페이지 파일입니다. 페이지 파일을 끄면 함께 사라집니다."),
            })
            {
                top.TryGetValue(file, out var e);
                res.Add(new SysFile { Id = id, Name = name, Desc = desc, Path = Path.Combine(root, file), Size = e.Size, Exists = e.Path != null });
            }
            long shadow = 0; bool known = false;
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT UsedSpace FROM Win32_ShadowStorage"))
                    foreach (System.Management.ManagementObject o in q.Get()) { shadow += Convert.ToInt64(o["UsedSpace"]); known = true; }
            }
            catch { }
            res.Add(new SysFile { Id = "restore", Name = "복원 지점 · 섀도 복사본", Desc = "시스템 복원 지점이 쓰는 공간 (모든 드라이브 합계). '시스템 보호' 에서 최대 크기를 줄일 수 있습니다.", Size = shadow, Exists = known });
            return res;
        }

        /// <summary>최대 절전 켜기 / 끄기 (powercfg /h on|off). 종료 코드</summary>
        public static int SetHibernate(bool on, out string output) => Kit.Run("powercfg.exe", "/h " + (on ? "on" : "off"), out output, 60000);

        // ── 열 때 정크 미리 검사 ──
        /// <summary>새 목록으로 조용히 검사 (화면에 있는 목록은 건드리지 않음)</summary>
        public static List<JunkCat> ScanJunkQuietly(CancellationToken ct)
        {
            var list = Junk.All();
            foreach (var c in list)
            {
                if (ct.IsCancellationRequested) break;
                try { Junk.Scan(c, ct); } catch (OperationCanceledException) { break; } catch (Exception ex) { c.Note = ex.Message; }
            }
            return ct.IsCancellationRequested ? null : list;
        }

        // ── 디스크 상태 (읽기 전용) ──
        public sealed class DiskInfo { public string Name, Media, Bus, Health; public long Size; public int? Temp, Wear; public long? Hours, ReadErrors; public bool Warn; }

        static long? Num(System.Management.ManagementBaseObject o, string p) { try { var v = o[p]; return v == null ? (long?)null : Convert.ToInt64(v); } catch { return null; } }

        /// <summary>물리 디스크 목록 (Storage WMI). 온도 · 수명 · 사용 시간은 장치가 알려 줄 때만 (보통 관리자 권한 필요)</summary>
        public static List<DiskInfo> Disks()
        {
            var res = new List<DiskInfo>();
            var scope = new System.Management.ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            using (var q = new System.Management.ManagementObjectSearcher(scope, new System.Management.ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                foreach (System.Management.ManagementObject o in q.Get())
                {
                    var d = new DiskInfo { Name = Convert.ToString(o["FriendlyName"]) ?? "?", Size = Num(o, "Size") ?? 0 };
                    long media = Num(o, "MediaType") ?? 0, bus = Num(o, "BusType") ?? 0, health = Num(o, "HealthStatus") ?? 5;
                    d.Media = media == 3 ? "HDD" : media == 4 ? "SSD" : media == 5 ? "SCM" : "?";
                    d.Bus = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 10 ? "SAS" : bus == 8 ? "RAID" : bus == 3 ? "ATA" : bus == 12 ? "SD" : bus == 13 ? "MMC" : bus == 15 ? "File" : bus == 16 ? "Storage Spaces" : "";
                    d.Health = health == 0 ? "정상" : health == 1 ? "주의" : health == 2 ? "나쁨" : "알 수 없음";
                    d.Warn = health == 1 || health == 2;
                    try
                    {
                        foreach (System.Management.ManagementObject r in o.GetRelated("MSFT_StorageReliabilityCounter"))
                        {
                            long? t = Num(r, "Temperature"), w = Num(r, "Wear");
                            if (t > 0) d.Temp = (int)t.Value;
                            if (w != null && (w > 0 || d.Media == "SSD")) d.Wear = (int)w.Value;
                            d.Hours = Num(r, "PowerOnHours"); d.ReadErrors = Num(r, "ReadErrorsUncorrected");
                            if (d.Wear >= 90 || d.ReadErrors > 0) d.Warn = true;
                        }
                    }
                    catch { }
                    res.Add(d);
                }
            return res;
        }

        // ── 시스템 튜닝: 레지스트리 값 바꾸기 · 원래 값 백업 · 정확히 되돌리기 ──
        public sealed class RegVal { public bool Machine; public string Key, Name; public int Value; public string Path => (Machine ? @"HKLM\" : @"HKCU\") + Key + @"\" + Name; }
        public sealed class SysLab
        {
            public string Id, Name, Desc, Risk;
            public bool Machine, Reboot;
            public RegVal[] Vals;
            /// <summary>켤 수 없는 까닭 (정책 등). 없으면 null</summary>
            public Func<string> Blocked;
        }

        /// <summary>시험용: 정하면 모든 값을 HKCU\&lt;TestRoot&gt;\HKLM|HKCU\… 로 바꿔 읽고 씀 (실제 시스템 값을 건드리지 않음)</summary>
        internal static string TestRoot;

        const string FsKey = @"SYSTEM\CurrentControlSet\Control\FileSystem";
        const string SenseKey = @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy";

        public static readonly SysLab[] SysLabs =
        {
            new SysLab
            {
                Id = "lastaccess", Name = "NTFS 마지막 접근 시간 기록 끄기", Machine = true, Reboot = true,
                Desc = "파일을 읽기만 해도 디스크에 쓰던 '마지막 접근 시간' 기록을 멈춰, 파일이 많은 폴더를 훑거나 여는 일이 빨라지고 디스크 쓰기가 줄어듭니다 (fsutil behavior set disablelastaccess 1 과 같음).",
                Risk = "'마지막으로 연 때' 를 보는 프로그램(백업 · 정리 도구, StoraNow 의 '접근 시간도 따지기' 기준)이 정확하지 않게 됩니다. 마지막 고친 시간은 그대로 기록됩니다.",
                Vals = new[] { new RegVal { Machine = true, Key = FsKey, Name = "NtfsDisableLastAccessUpdate", Value = unchecked((int)0x80000001) } },
            },
            new SysLab
            {
                Id = "ntfsmem", Name = "NTFS 캐시 늘리기", Machine = true, Reboot = true,
                Desc = "NTFS 가 폴더 · 파일 정보를 메모리에 더 많이 담아 두게 해, 파일이 아주 많은 드라이브를 훑을 때 빨라집니다 (fsutil behavior set memoryusage 2 와 같음).",
                Risk = "커널 메모리를 조금 더 씁니다. 메모리가 8GB 보다 적은 PC 에서는 다른 프로그램이 느려질 수 있습니다.",
                Vals = new[] { new RegVal { Machine = true, Key = FsKey, Name = "NtfsMemoryUsage", Value = 2 } },
            },
            new SysLab
            {
                Id = "storagesense", Name = "저장 공간 센스: 임시 파일만 자동 정리",
                Desc = "Windows 저장 공간 센스를 켜서, 디스크 공간이 모자랄 때 앱이 쓰지 않는 임시 파일을 Windows 가 알아서 지우게 합니다. 휴지통 · 받은 파일 자동 비우기는 꺼 둡니다.",
                Risk = "앱이 쓰지 않는 임시 파일만 지웁니다 (정크 정리의 임시 파일과 같은 종류). 켜져 있는 동안 휴지통 · 받은 파일 자동 비우기를 꺼 두며, 끄면 원래 설정으로 돌아갑니다.",
                Vals = new[]
                {
                    new RegVal { Key = SenseKey, Name = "01", Value = 1 },     // 저장 공간 센스 켜기
                    new RegVal { Key = SenseKey, Name = "04", Value = 1 },     // 앱이 쓰지 않는 임시 파일 지우기
                    new RegVal { Key = SenseKey, Name = "08", Value = 0 },     // 휴지통 자동 비우기 끔
                    new RegVal { Key = SenseKey, Name = "32", Value = 0 },     // 받은 파일 자동 비우기 끔
                    new RegVal { Key = SenseKey, Name = "2048", Value = 0 },   // 실행: 디스크 공간이 부족할 때
                },
                Blocked = () =>
                {
                    try
                    {
                        using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Default))
                        using (var k = b.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\StorageSense"))
                            if (k?.GetValue("AllowStorageSenseGlobal") is int v && v == 0) return "조직 정책으로 저장 공간 센스가 막혀 있습니다.";
                    }
                    catch { }
                    return null;
                },
            },
        };
        public static SysLab Sys(string id) => SysLabs.FirstOrDefault(x => x.Id == id);

        static RegistryKey Base(bool machine)
        {
            if (TestRoot != null) return Registry.CurrentUser.CreateSubKey(TestRoot + (machine ? @"\HKLM" : @"\HKCU"));
            return RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
        }

        /// <summary>지금 값: (있음, DWORD 값, DWORD 가 아닌 다른 형식인가)</summary>
        public static (bool exists, int value, bool otherKind) Read(RegVal v)
        {
            using (var b = Base(v.Machine))
            using (var k = b.OpenSubKey(v.Key))
            {
                if (k == null || !k.GetValueNames().Contains(v.Name, StringComparer.OrdinalIgnoreCase)) return (false, 0, false);
                if (k.GetValueKind(v.Name) != RegistryValueKind.DWord) return (true, 0, true);
                return (true, (int)k.GetValue(v.Name), false);
            }
        }
        static void Write(RegVal v, bool exists, int value)
        {
            using (var b = Base(v.Machine))
            {
                if (!exists) { using (var k = b.OpenSubKey(v.Key, true)) k?.DeleteValue(v.Name, false); return; }
                using (var k = b.CreateSubKey(v.Key)) k.SetValue(v.Name, value, RegistryValueKind.DWord);
            }
        }

        static string BakKey(SysLab x, RegVal v) => "lab.bak." + x.Id + "." + v.Name;
        public static bool HasBackup(SysLab x) => x.Vals.Any(v => Kit.GetRaw(BakKey(x, v)) != null);
        public static bool AnyBackup => SysLabs.Any(HasBackup);
        public static string Hex(int v) => v < 0 || v > 9 ? "0x" + ((uint)v).ToString("X") : v.ToString();

        /// <summary>지금 값 한 줄 (예: NtfsMemoryUsage = 2)</summary>
        public static string Now(SysLab x)
        {
            try { return string.Join(" · ", x.Vals.Select(v => { var r = Read(v); return v.Name + " = " + (!r.exists ? I18n.T("없음") : r.otherKind ? "?" : Hex(r.value)); })); }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>켜기: 원래 값을 먼저 저장(이미 백업이 있으면 그 처음 값을 유지)하고 새 값을 씀. 실패하면 되돌리고 예외</summary>
        public static void Apply(SysLab x)
        {
            string why = x.Blocked?.Invoke();
            if (why != null) throw new InvalidOperationException(I18n.T(why));
            if (x.Machine && TestRoot == null && !Kit.IsAdmin) throw new UnauthorizedAccessException(I18n.T("관리자 권한이 필요합니다."));
            var cur = x.Vals.ToDictionary(v => v, Read);   // 모두 먼저 읽고 형식을 확인한 뒤에 백업 · 쓰기
            foreach (var v in x.Vals) if (cur[v].otherKind) throw new InvalidOperationException(I18n.F("{0} 값의 형식이 예상과 달라 건드리지 않습니다.", v.Path));
            foreach (var v in x.Vals)
                if (Kit.GetRaw(BakKey(x, v)) == null) Kit.Set(BakKey(x, v), cur[v].exists ? "d:" + ((uint)cur[v].value).ToString() : "-");
            try { foreach (var v in x.Vals) Write(v, true, v.Value); }
            catch { Revert(x); throw; }
            Kit.Set("lab." + x.Id, true);
            Kit.Log("실험실 시스템 튜닝 켬: " + x.Id + " — " + string.Join(", ", x.Vals.Select(v => v.Path + "=" + Hex(v.Value))));
        }

        /// <summary>끄기: 저장해 둔 원래 값으로 정확히 되돌림 (없던 값은 지움). 실패한 값 목록 (빈 목록 = 다 됨)</summary>
        public static List<string> Revert(SysLab x)
        {
            var fail = new List<string>();
            foreach (var v in x.Vals)
            {
                string bak = Kit.Get(BakKey(x, v), null);
                if (bak == null) continue;
                try
                {
                    if (bak == "-") Write(v, false, 0);
                    else if (bak.StartsWith("d:") && uint.TryParse(bak.Substring(2), out uint u)) Write(v, true, unchecked((int)u));
                    else throw new FormatException(bak);
                    Kit.Set(BakKey(x, v), null);
                }
                catch (Exception ex) { fail.Add(v.Path + ": " + ex.Message); }
            }
            if (fail.Count == 0) Kit.Set("lab." + x.Id, false);
            Kit.Log("실험실 시스템 튜닝 되돌림: " + x.Id + (fail.Count > 0 ? " (실패: " + string.Join("; ", fail) + ")" : ""));
            return fail;
        }

        /// <summary>백업이 있는 시스템 튜닝을 모두 되돌림. 관리자 권한이 없으면 HKLM 것은 건너뛰고 needAdmin = true</summary>
        public static List<string> RevertAll(out bool needAdmin)
        {
            needAdmin = false;
            var fail = new List<string>();
            foreach (var x in SysLabs.Where(HasBackup))
            {
                if (x.Machine && TestRoot == null && !Kit.IsAdmin) { needAdmin = true; continue; }
                fail.AddRange(Revert(x));
            }
            // '시스템 큰 파일' 에서 StoraNow 로 끈 최대 절전도 다시 켬 (원래 켜져 있었을 때만 기록됨)
            if (Kit.Get("lab.bak.hibernate", "") == "on" && TestRoot == null)
            {
                if (!Kit.IsAdmin) needAdmin = true;
                else if (SetHibernate(true, out string o) == 0) { Kit.Set("lab.bak.hibernate", ""); Kit.Log("최대 절전 원래대로 켬 (powercfg /h on)"); }
                else fail.Add("powercfg /h on: " + (o ?? "").Trim());
            }
            return fail;
        }
    }
}
