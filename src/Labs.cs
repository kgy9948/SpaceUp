// 실험실 (Labs): 기본 꺼짐. 켜야만 메뉴 · 버튼이 생기고, 꺼져 있으면 앱 동작에 영향이 없다.
//  - similar  : 비슷한 사진 찾기 (dHash — 크기 · 압축만 다른 사진도 묶음)
//  - compress : 폴더 NTFS 압축 (compact.exe) — 파일을 지우지 않고 디스크 공간만 줄임
//  - sysfiles : 시스템 큰 파일 (최대 절전 · 페이지 · 스왑 파일 · 복원 지점) 보기, 최대 절전 끄기
//  - autoscan : 앱을 열면 정크를 미리 검사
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
    }
}
