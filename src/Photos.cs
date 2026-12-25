// 닮은 사진 고르기: 같은 사진의 다른 크기 · 연달아 찍은 사진을 묶고, 가장 나은 한 장을 '까닭과 함께' 추천한다.
// 추천은 차이가 분명할 때만. 고르는 것은 사람: 여기서는 아무것도 지울 것으로 표시하지 않는다.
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
    public sealed class Photo
    {
        public FEntry File; public int W, H; public ulong Hash; public byte[] Tiny; public double Sharp, Clip; public DateTime? Taken;
        /// <summary>가장 또렷한 자리 (0~1): 확대해서 견줄 곳</summary>
        public PointF Focus = new PointF(0.5f, 0.5f);
        public long Pixels => (long)W * H;
        public string Ext => Path.GetExtension(File.Path).ToLowerInvariant();
    }
    public sealed class PhotoGroup
    {
        public List<Photo> Photos = new List<Photo>();
        /// <summary>같은 사진의 크기 · 화질만 다른 것 (아니면 연달아 찍었거나 비슷하게 찍은 것)</summary>
        public bool SamePicture;
        /// <summary>추천 (차이가 분명하지 않으면 null) · 까닭</summary>
        public Photo Best; public string Reason;
        public long Others => Best == null ? 0 : Photos.Where(p => p != Best).Sum(p => p.File.Size);
    }

    public static class Photos
    {
        static readonly string[] ImgExt = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff" };
        static readonly string[] NoRead = { ".webp", ".heic", ".heif", ".avif" };
        public static bool IsImage(string p) => ImgExt.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase);
        /// <summary>지난 검사에서 읽지 못한 사진 수 (webp · heic 등)</summary>
        public static int Unread;

        /// <summary>EXIF 방향대로 돌리기</summary>
        internal static void Orient(Image img)
        {
            try
            {
                if (!img.PropertyIdList.Contains(0x0112)) return;
                switch (BitConverter.ToUInt16(img.GetPropertyItem(0x0112).Value, 0))
                {
                    case 2: img.RotateFlip(RotateFlipType.RotateNoneFlipX); break; case 3: img.RotateFlip(RotateFlipType.Rotate180FlipNone); break; case 4: img.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                    case 5: img.RotateFlip(RotateFlipType.Rotate90FlipX); break; case 6: img.RotateFlip(RotateFlipType.Rotate90FlipNone); break; case 7: img.RotateFlip(RotateFlipType.Rotate270FlipX); break; case 8: img.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
            }
            catch { }
        }
        static byte[] Gray(Image src, int w, int h)
        {
            using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(bmp)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.Clear(Color.White); g.DrawImage(src, new Rectangle(0, 0, w, h)); }
                var d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                var row = new byte[d.Stride]; var res = new byte[w * h];
                for (int y = 0; y < h; y++) { Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length); for (int x = 0; x < w; x++) res[y * w + x] = (byte)((row[x * 3 + 2] * 299 + row[x * 3 + 1] * 587 + row[x * 3] * 114) / 1000); }
                bmp.UnlockBits(d); return res;
            }
        }

        /// <summary>사진 하나 재기. 못 읽으면 null</summary>
        public static Photo Read(FEntry f)
        {
            try
            {
                using (var fs = new FileStream(Safe.Long(f.Path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                using (var img = Image.FromStream(fs, false, false))
                {
                    if ((long)img.Width * img.Height > 150L * 1000 * 1000) return null;
                    var p = new Photo { File = f, W = img.Width, H = img.Height };
                    try { if (img.PropertyIdList.Contains(0x9003) && DateTime.TryParseExact(System.Text.Encoding.ASCII.GetString(img.GetPropertyItem(0x9003).Value).TrimEnd('\0', ' '), "yyyy:MM:dd HH:mm:ss", null, System.Globalization.DateTimeStyles.None, out var t)) p.Taken = t; } catch { }
                    // 먼저 긴 변 640 으로 한 번만 줄이고, 나머지는 거기서 잼
                    double k = Math.Min(1, 640.0 / Math.Max(img.Width, img.Height)); int w = Math.Max(1, (int)Math.Round(img.Width * k)), h = Math.Max(1, (int)Math.Round(img.Height * k));
                    using (var small = new Bitmap(w, h, PixelFormat.Format24bppRgb))
                    {
                        using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.Clear(Color.White); g.DrawImage(img, new Rectangle(0, 0, w, h)); }
                        try { if (img.PropertyIdList.Contains(0x0112)) small.SetPropertyItem(img.GetPropertyItem(0x0112)); } catch { }
                        Orient(small); w = small.Width; h = small.Height; if (w < h != p.W < p.H) { int q = p.W; p.W = p.H; p.H = q; }
                        var px = Gray(small, 9, 8); ulong bits = 0; int bit = 0;
                        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++, bit++) if (px[y * 9 + x] > px[y * 9 + x + 1]) bits |= 1UL << bit;
                        p.Hash = bits; p.Tiny = Gray(small, 24, 24);
                        var full = Gray(small, w, h); long clip = 0; foreach (var v in full) if (v <= 3 || v >= 252) clip++;
                        p.Clip = clip / (double)full.Length;
                        p.Sharp = Sharpness(full, w, h, out p.Focus);
                    }
                    return p;
                }
            }
            catch { return null; }
        }
        /// <summary>선명도: 3x3 으로 살짝 고른 뒤 라플라시안의 세기. 칸(8x8)마다 재서 가장 또렷한 1/4 의 평균 (배경이 흐린 사진도 주인공으로 비교)</summary>
        static double Sharpness(byte[] g, int w, int h, out PointF focus)
        {
            focus = new PointF(0.5f, 0.5f);
            if (w < 32 || h < 32) return 0;
            var s = new int[w * h];
            for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++) { int i = y * w + x; s[i] = (g[i] * 4 + (g[i - 1] + g[i + 1] + g[i - w] + g[i + w]) * 2 + g[i - w - 1] + g[i - w + 1] + g[i + w - 1] + g[i + w + 1]) / 4; }
            var sum = new double[64]; var n = new int[64];
            for (int y = 2; y < h - 2; y++) for (int x = 2; x < w - 2; x++) { int i = y * w + x; double l = 4 * s[i] - s[i - 1] - s[i + 1] - s[i - w] - s[i + w]; int c = y * 8 / h * 8 + x * 8 / w; sum[c] += l * l; n[c]++; }
            int top = Enumerable.Range(0, 64).OrderByDescending(c => sum[c] / Math.Max(1, n[c])).First(); focus = new PointF((top % 8 + 0.5f) / 8, (top / 8 + 0.5f) / 8);
            return Enumerable.Range(0, 64).Select(c => sum[c] / Math.Max(1, n[c])).OrderByDescending(v => v).Take(16).Average();
        }

        static int Bits(ulong v) { v -= (v >> 1) & 0x5555555555555555UL; v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL); return (int)((((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL) * 0x0101010101010101UL) >> 56); }
        /// <summary>작은 그림(24x24)의 차이: 밝기를 맞춘 뒤 평균 차이 (0 = 같음)</summary>
        static double Diff(byte[] a, byte[] b)
        {
            double ma = 0, mb = 0; for (int i = 0; i < a.Length; i++) { ma += a[i]; mb += b[i]; } ma /= a.Length; mb /= b.Length;
            double d = 0; for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - ma - (b[i] - mb)); return d / a.Length;
        }
        static double MeanGap(byte[] a, byte[] b) => Math.Abs(a.Average(x => (double)x) - b.Average(x => (double)x));

        /// <summary>닮은 사진 묶음 (dist: 64비트 해시에서 달라도 되는 비트 수 0~12, 기본 6)</summary>
        public static List<PhotoGroup> Find(IEnumerable<string> roots, int dist, CancellationToken ct, Action<double, string> progress = null)
        {
            Finder.LoadExclusions(); Safe.CloudSkipped = 0; Unread = 0; int unread = 0;
            progress?.Invoke(0, "사진 목록 만드는 중…");
            var all = new ConcurrentBag<FEntry>();
            FastFs.Walk(roots, e =>
            {
                if (e.Size < 8 << 10 || e.Size > 80L << 20 || (e.Attr & FileAttributes.System) != 0) return;
                if (NoRead.Contains(Path.GetExtension(e.Path), StringComparer.OrdinalIgnoreCase)) { Interlocked.Increment(ref unread); return; }
                if (IsImage(e.Path) && !Safe.SkipCloud(e.Attr)) all.Add(e);
            }, ct, d => Finder.Skip(d) || d.EndsWith(@"\AppData", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(d).StartsWith("."));
            var files = all.GroupBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Take(30000).ToList();
            var ph = new Photo[files.Count]; int done = 0;
            Parallel.For(0, files.Count, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
            {
                ph[i] = Read(files[i]); if (ph[i] == null) Interlocked.Increment(ref unread);
                int d = Interlocked.Increment(ref done); if ((d & 15) == 0) progress?.Invoke(d / (double)files.Count * 0.95, I18n.F("사진 {0} / {1}", d, files.Count));
            });
            Unread = unread;
            // 한 가지 색으로 칠한 그림은 서로 다 닮아 보이므로 뺌
            var ok = ph.Where(p => p != null && p.Hash != 0 && p.Hash != ulong.MaxValue && Flat(p.Tiny) > 4).ToList();
            progress?.Invoke(0.96, "비교 중…");
            return Group(ok, dist, ct);
        }
        static double Flat(byte[] t) { double m = t.Average(x => (double)x); return Math.Sqrt(t.Average(x => (x - m) * (x - m))); }

        /// <summary>묶기: 묶음의 첫 사진과 직접 닮은 것만 (닮은 것의 닮은 것이 끝없이 이어지지 않게)</summary>
        internal static List<PhotoGroup> Group(List<Photo> ok, int dist, CancellationToken ct)
        {
            dist = Math.Max(0, Math.Min(12, dist));
            var used = new bool[ok.Count]; var res = new List<PhotoGroup>();
            var order = Enumerable.Range(0, ok.Count).OrderByDescending(i => ok[i].Pixels).ThenByDescending(i => ok[i].File.Size).ToArray();
            for (int a = 0; a < order.Length; a++)
            {
                int i = order[a]; if (used[i]) continue; if ((a & 63) == 0) ct.ThrowIfCancellationRequested();
                PhotoGroup g = null; double ra = ok[i].W / (double)ok[i].H;
                for (int b = a + 1; b < order.Length; b++)
                {
                    int j = order[b]; if (used[j] || Bits(ok[i].Hash ^ ok[j].Hash) > dist) continue;
                    double rb = ok[j].W / (double)ok[j].H; if (Math.Abs(ra / rb - 1) > 0.12 || Diff(ok[i].Tiny, ok[j].Tiny) > 14) continue;
                    if (g == null) { g = new PhotoGroup(); g.Photos.Add(ok[i]); used[i] = true; }
                    g.Photos.Add(ok[j]); used[j] = true;
                }
                if (g != null) { Judge(g); res.Add(g); }
            }
            return res.OrderByDescending(g => g.Photos.Sum(p => p.File.Size) - g.Photos.Max(p => p.File.Size)).ToList();
        }

        /// <summary>한 장 추천: 차이가 분명할 때만. 아니면 Best = null</summary>
        internal static void Judge(PhotoGroup g)
        {
            var l = g.Photos; var lead = l[0];
            g.SamePicture = l.Skip(1).All(p => Diff(lead.Tiny, p.Tiny) < 1.6 && MeanGap(lead.Tiny, p.Tiny) < 3 && Math.Abs(lead.W / (double)lead.H / (p.W / (double)p.H) - 1) < 0.02) && !Apart(l);
            if (g.SamePicture)
            {
                var o = l.OrderByDescending(p => p.Pixels).ThenByDescending(p => p.File.Size).ToList();
                if (o[0].Pixels >= o[1].Pixels * 1.15)
                {
                    // 작은 것을 억지로 키운 사진: 같은 크기로 줄여 보면 훨씬 흐림 → 추천하지 않음
                    if (o.Skip(1).Any(p => p.Sharp > o[0].Sharp * 1.35)) { g.Reason = "큰 사진이 오히려 흐립니다. 키운 사진일 수 있으니 직접 보고 고르세요."; return; }
                    g.Best = o[0]; g.Reason = "같은 사진 가운데 가장 큽니다"; return;
                }
                var top = o.Where(p => p.Pixels >= o[0].Pixels / 1.15).OrderByDescending(p => p.File.Size).ToList();
                if (top.Select(p => p.Ext == ".jpeg" ? ".jpg" : p.Ext).Distinct().Count() == 1 && top[0].File.Size >= top[1].File.Size * 1.15) { g.Best = top[0]; g.Reason = "크기는 같고 가장 덜 압축됐습니다"; return; }
                g.Reason = "거의 같습니다. 어느 것을 남겨도 비슷합니다."; return;
            }
            var s = l.OrderByDescending(p => p.Sharp).ToList();
            if (s[0].Sharp >= s[1].Sharp * 1.3 && s[0].Sharp > 20 && s[0].Clip <= l.Min(p => p.Clip) + 0.05 && s[0].Pixels >= l.Max(p => p.Pixels) * 0.8) { g.Best = s[0]; g.Reason = "가장 또렷합니다"; return; }
            g.Reason = "차이가 뚜렷하지 않습니다. 표정 · 구도를 보고 고르세요.";
        }
        /// <summary>찍은 시각이 서로 다르면 같은 사진이 아님 (연달아 찍은 것)</summary>
        static bool Apart(List<Photo> l) { var t = l.Where(p => p.Taken != null).Select(p => p.Taken.Value).Distinct().ToList(); return t.Count > 1; }
    }
}
