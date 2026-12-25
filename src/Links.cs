// 지우거나 옮기기 전에 꼭 거치는 확인: 긴 경로, 파일 정보(FILETIME 그대로), 클라우드 전용 파일, 폴더 밖으로 나가는 링크.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace StoraNow
{
    /// <summary>파일 · 폴더 정보 (시간은 FILETIME 그대로라 1/10,000,000초까지 정확)</summary>
    public struct Stat
    {
        public FileAttributes Attr; public long Create, Access, Write, Size;
        public bool IsDir => (Attr & FileAttributes.Directory) != 0;
        public bool IsLink => (Attr & FileAttributes.ReparsePoint) != 0;
        public DateTime WriteTime => Write <= 0 ? DateTime.MinValue : DateTime.FromFileTimeUtc(Write).ToLocalTime();
    }

    public static class Safe
    {
        /// <summary>시험용: 정하면 이 폴더 밖의 것은 지우지도 옮기지도 못하고(예외), 정크 위치 · 되돌림 상자도 모두 이 폴더 안으로 바뀐다</summary>
        internal static string TestRoot = null, TestRoot2 = null;   // TestRoot2: 다른 드라이브로 꺼내기 시험
        internal static void Guard(string path)
        {
            if (TestRoot == null) return;
            string p = Path.GetFullPath(Short(path)), r = TestRoot.TrimEnd('\\') + "\\";
            if (!p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && (TestRoot2 == null || !p.StartsWith(TestRoot2.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("시험 폴더 밖: " + path);
        }

        public static string Long(string p) => p.StartsWith(@"\\?\") ? p : p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        public static string Short(string p) => p.StartsWith(@"\\?\UNC\") ? @"\\" + p.Substring(8) : p.StartsWith(@"\\?\") ? p.Substring(4) : p;

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct FAD { public FileAttributes a; public long c, x, w; public uint hi, lo; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetFileAttributesEx(string p, int level, out FAD d);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool SetFileAttributes(string p, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool MoveFileEx(string from, string to, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool CreateDirectory(string p, IntPtr sa);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool RemoveDirectory(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern bool DeleteFile(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFileTime(Microsoft.Win32.SafeHandles.SafeFileHandle h, ref long c, ref long a, ref long w);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumePathName(string p, System.Text.StringBuilder b, int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetDiskFreeSpaceEx(string p, out ulong mine, out ulong total, out ulong free);

        public static bool TryStat(string path, out Stat s)
        {
            s = default(Stat);
            if (!GetFileAttributesEx(Long(path), 0, out var d)) return false;
            s = new Stat { Attr = d.a, Create = d.c, Access = d.x, Write = d.w, Size = ((long)d.hi << 32) | d.lo };
            return true;
        }
        public static bool Exists(string path) => TryStat(path, out _);

        /// <summary>시간을 그대로 되돌려 놓음 (파일 · 폴더 모두). 읽기 전용이면 부르는 쪽이 먼저 풀 것</summary>
        internal static bool SetTimes(string path, long create, long access, long write)
        {
            using (var h = CreateFile(Long(path), 0x100 /*WRITE_ATTRIBUTES*/, 7, IntPtr.Zero, 3, 0x02200000 /*BACKUP_SEMANTICS | OPEN_REPARSE_POINT*/, IntPtr.Zero))
                return !h.IsInvalid && SetFileTime(h, ref create, ref access, ref write);
        }
        const uint Settable = 0x1 | 0x2 | 0x4 | 0x20 | 0x80 | 0x100 | 0x2000;   // 읽기 전용 · 숨김 · 시스템 · 보관 · 보통 · 임시 · 색인 안 함
        internal static void SetAttr(string path, FileAttributes a) { uint v = (uint)a & Settable; SetFileAttributes(Long(path), v == 0 ? 0x80 : v); }

        /// <summary>이 경로가 들어 있는 볼륨의 뿌리 (폴더에 붙인 드라이브도 구별)</summary>
        public static string Volume(string path)
        {
            var b = new System.Text.StringBuilder(1024);
            string p = path.Length >= 1000 ? Path.GetPathRoot(path) : path;
            return GetVolumePathName(p, b, b.Capacity) ? Short(b.ToString()) : Path.GetPathRoot(path);
        }
        public static long FreeSpace(string dir) => GetDiskFreeSpaceEx(Long(dir), out var mine, out _, out _) ? (long)mine : -1;

        // ── 클라우드에만 있는 파일 (OneDrive 등): 열면 내려받고, 지우면 클라우드에서도 지워짐 → 건드리지 않음 ──
        const uint CloudBits = 0x1000 | 0x40000 | 0x400000;   // OFFLINE | RECALL_ON_OPEN | RECALL_ON_DATA_ACCESS
        public static bool IsCloud(FileAttributes a) => ((uint)a & CloudBits) != 0;
        static int _cloud;
        /// <summary>지난 검사에서 뺀 클라우드 전용 파일 수</summary>
        public static int CloudSkipped { get => _cloud; set => _cloud = value; }
        /// <summary>검사에서 뺄 클라우드 파일인가 (세어 둠)</summary>
        public static bool SkipCloud(FileAttributes a) { if (!IsCloud(a)) return false; System.Threading.Interlocked.Increment(ref _cloud); return true; }

        // ── 링크: 검사할 때 고른 폴더까지의 링크는 사용자가 아는 것, 그 아래에 있는 링크는 따라가지 않음 ──
        static readonly ConcurrentDictionary<string, bool> Known = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        /// <summary>검사 시작 위치로 가는 길에 있는 링크는 허락된 것으로 기억</summary>
        public static void KnowRoot(string root) { foreach (var l in LinksOn(root, true)) Known[l] = true; }
        /// <summary>경로 위에 있는 링크 폴더들 (self = 자기 자신도)</summary>
        public static List<string> LinksOn(string path, bool self = false)
        {
            var r = new List<string>();
            for (string d = self ? path.TrimEnd('\\') : Path.GetDirectoryName(path); d != null && d.Length > 3; d = Path.GetDirectoryName(d))
                if (TryStat(d, out var s) && s.IsLink && s.IsDir) r.Add(d);
            return r;
        }
        /// <summary>검사한 뒤에 가는 길이 다른 곳으로 이어지는 링크로 바뀌었는가 (폴더마다 한 번만 보도록 cache)</summary>
        public static bool Strayed(string path, Dictionary<string, bool> cache, ICollection<string> allowed = null)
        {
            string d = Path.GetDirectoryName(path); if (d == null) return false;
            if (cache.TryGetValue(d, out bool v)) return v;
            v = false;
            foreach (var l in LinksOn(path)) if (!Known.ContainsKey(l) && (allowed == null || !allowed.Contains(l))) { v = true; break; }
            return cache[d] = v;
        }

        /// <summary>폴더를 통째로 지움. 안에 있는 링크는 링크만 지우고 따라 들어가지 않음</summary>
        internal static bool DeleteTree(string dir)
        {
            Guard(dir);
            if (!TryStat(dir, out var s)) return true;
            if (s.IsDir && !s.IsLink)
            {
                var names = new List<string>();
                try { foreach (var e in Directory.EnumerateFileSystemEntries(Long(dir))) names.Add(e); } catch { return false; }
                foreach (var e in names) DeleteTree(e);
            }
            if ((s.Attr & FileAttributes.ReadOnly) != 0) SetFileAttributes(Long(dir), 0x80);
            return s.IsDir ? RemoveDirectory(Long(dir)) : DeleteFile(Long(dir));
        }
    }
}
