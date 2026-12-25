// SpaceUpTests.exe <시험 폴더> [다른 드라이브의 시험 폴더]   — 창 없이. 시험 폴더 안에 만든 파일만 건드림
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using NowKit;

namespace StoraNow
{
    static partial class Tests
    {
        static int _ok, _bad; static string R;
        static void Is(string name, bool ok, string more = "") { if (ok) _ok++; else _bad++; Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + (ok || more.Length == 0 ? "" : "   → " + more)); }
        static string P(params string[] p) => Path.Combine(new[] { R }.Concat(p).ToArray());
        static string Put(string rel, int size = 100, int daysAgo = 0, string text = null)
        {
            string f = P(rel); Directory.CreateDirectory(Safe.Long(Path.GetDirectoryName(f)));
            var b = text != null ? Encoding.UTF8.GetBytes(text) : new byte[size]; if (text == null) new Random(rel.GetHashCode()).NextBytes(b); File.WriteAllBytes(Safe.Long(f), b);
            if (daysAgo != 0) { var t = DateTime.Now.AddDays(-daysAgo); File.SetCreationTime(Safe.Long(f), t.AddDays(-1)); File.SetLastWriteTime(Safe.Long(f), t); File.SetLastAccessTime(Safe.Long(f), t); }
            return f;
        }
        static string Sum(string f) { using (var h = System.Security.Cryptography.SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(File.ReadAllBytes(Safe.Long(f)))); }
        static UndoBox.Batch Last() => UndoBox.All().First();
        static CancellationToken No => CancellationToken.None;
        static string Cmd(string c) { using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + c + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { var s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return s; } }
        static void Junction(string link, string to) => Cmd("mklink /J \"" + link + "\" \"" + to + "\"");

        static void Meta() { Kit.Meta = new AppMeta { Name = "SpaceUp", Repo = "kgy9948/SpaceUp", Brand = Color.FromArgb(0x2C, 0x7A, 0x2E), BrandDark = Color.FromArgb(0x3E, 0xAB, 0x40), NeedsAdmin = true, Cli = true, DescKo = "", DescEn = "" }; }
        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (!Kit.Portable) { Console.WriteLine("exe 옆에 portable.txt 가 있어야 합니다 (실제 설정을 건드리지 않게)"); return 2; }
            Meta(); I18n.Init("ko");
            if (a.Length > 1 && a[0] == "gui") return Gui(a.Skip(1).ToArray());
            if (a.Length > 1 && a[0] == "scan") return ScanCost(a[1]);
            R = Path.GetFullPath(a[0]); if (Directory.Exists(R)) { Console.WriteLine("이미 있는 폴더에서는 시험하지 않습니다: " + R); return 2; }
            Directory.CreateDirectory(R); Safe.TestRoot = R; if (a.Length > 1) { Safe.TestRoot2 = Path.Combine(Path.GetFullPath(a[1]), DateTime.Now.ToString("HHmmss")); Directory.CreateDirectory(Safe.TestRoot2); }
            foreach (var m in typeof(Tests).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Where(m => m.Name.StartsWith("T_")))
                try { Console.WriteLine("── " + m.Name.Substring(2)); m.Invoke(null, null); } catch (Exception ex) { Is(m.Name, false, ex.GetBaseException().ToString()); }
            Console.WriteLine(_bad == 0 ? "ALL PASS " + _ok : _bad + " FAIL / " + (_ok + _bad)); return _bad == 0 ? 0 : 1;
        }

        // ── 되돌림 상자 ──
        static void T_BoxRoundTrip()
        {
            string longDir = "box\\긴 폴더 이름\\" + string.Join("\\", Enumerable.Repeat("아주 긴 폴더 이름을 여러 번 겹쳐서 이백육십 자를 넘긴다", 9));
            var fs = new[] { Put("box\\보고서 (최종).txt", 0, 40, "안녕"), Put("box\\읽기전용.bin", 5000, 400), Put("box\\숨김.dat", 10, 3), Put(longDir + "\\끝 파일.mp4", 9000, 100), Put("box\\빈 파일.txt", 0, 5), Put("box\\a|b".Replace("|", "ㅣ") + "\\🎬 emoji é.txt", 20, 9), Put("box\\짝 없는 \uD83D 이름.txt", 20, 9) };
            Safe.SetAttr(fs[1], FileAttributes.ReadOnly | FileAttributes.NotContentIndexed); Safe.SetAttr(fs[2], FileAttributes.Hidden | FileAttributes.System);
            Cmd("echo memo>\"" + fs[0] + ":memo\"");
            Directory.SetLastWriteTime(P("box"), DateTime.Now.AddDays(-50));
            var st = fs.Select(f => { Safe.TryStat(f, out var s); return s; }).ToArray(); var h = fs.Select(Sum).ToArray();
            for (int i = 0; i < fs.Length; i++) Safe.TryStat(fs[i], out st[i]);   // 읽은 뒤의 접근 시간
            Safe.TryStat(P("box"), out var dir0);
            var r = UndoBox.Put(fs, "시험", 14, No);
            Is("모두 담김", r.Done == fs.Length && r.FailCount == 0, r.WhyText); Is("원래 자리에서 사라짐", fs.All(f => !Safe.Exists(f)));
            var b = Last(); Is("크기 · 개수 · 까닭 · 기한", b.Count == fs.Length && b.Size == st.Sum(s => s.Size) && b.Why == "시험" && Math.Abs((b.Until - DateTime.Now).TotalDays - 14) < 0.01);
            var b2 = UndoBox.Restore(b, null, null, No);
            Is("모두 되돌아옴", b2.Done == fs.Length && b2.FailCount == 0, b2.WhyText);
            Is("내용 같음 (긴 경로 · 짝 없는 글자 포함)", fs.Select(Sum).SequenceEqual(h));
            bool same = true; string diff = ""; for (int i = 0; i < fs.Length; i++) { Safe.TryStat(fs[i], out var s); if (s.Create != st[i].Create || s.Write != st[i].Write || s.Attr != st[i].Attr) { same = false; diff += Path.GetFileName(fs[i]) + " " + s.Attr + "/" + st[i].Attr + " " + (s.Create - st[i].Create) + " "; } }
            Is("만든 · 고친 시간과 속성이 그대로", same, diff);
            Is("딸린 스트림도 그대로", Cmd("more<\"" + fs[0] + ":memo\"").Trim() == "memo");
            Safe.TryStat(P("box"), out var dir1); Is("폴더의 고친 시간도 그대로", dir1.Write == dir0.Write);
            Is("다 되돌린 묶음은 없어짐", !UndoBox.All().Any(x => x.Id == b.Id));
        }
        static void T_BoxConflicts()
        {
            var f = Put("conf\\같은 이름.txt", 0, 10, "옛것"); var g = Put("conf\\sub\\깊은.txt", 50, 10); UndoBox.Put(new[] { f, g }, "충돌", 14, No);
            Put("conf\\같은 이름.txt", 0, 0, "새것"); Directory.Delete(P("conf\\sub"));
            var r = UndoBox.Restore(Last(), null, null, No);
            Is("덮어쓰지 않음", File.ReadAllText(f) == "새것" && r.Renamed == 1 && File.ReadAllText(P("conf\\같은 이름 (되돌림).txt")) == "옛것");
            Is("없어진 폴더를 다시 만듦", File.Exists(g) && r.Done == 2);
        }
        static void T_BoxInUse()
        {
            var a = Put("use\\쓰는 중.bin", 100); var b = Put("use\\안 씀.bin", 100);
            using (new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var r = UndoBox.Put(new[] { a, b }, "사용 중", 14, No);
                Is("쓰는 파일은 그대로 두고 까닭을 말함", r.Done == 1 && File.Exists(a) && !File.Exists(b) && r.Why.TryGetValue(UndoBox.InUse, out int n) && n == 1, r.WhyText);
            }
            var bt = Last(); var it = UndoBox.Items(bt); Is("목록에는 실제로 담긴 것만", it.Count == 1 && it[0].Path == b);
            using (new FileStream(UndoBox.Inside(bt, it[0]), FileMode.Open, FileAccess.Read, FileShare.Read))
            { var r = UndoBox.Restore(bt, null, null, No); Is("상자 안의 파일이 쓰이는 중이면 상자에 남김", r.Done == 0 && r.FailCount == 1 && UndoBox.Items(Last()).Count == 1); }
            UndoBox.Restore(Last(), null, null, No); Is("놓아 주면 되돌아옴", File.Exists(b));
        }
        static void T_BoxLinks()
        {
            string outside = P("outside"); var victim = Put("outside\\소중한 것.txt", 0, 30, "지키기"); Put("link\\real\\x.txt", 40, 30);
            Junction(P("link\\jump"), outside); var seen = new List<string>();
            FastFs.Walk(new[] { P("link") }, e => { lock (seen) seen.Add(e.Path); }, No); Is("검사는 링크를 따라가지 않음", seen.Count == 1);
            var r = UndoBox.Put(new[] { P("link\\jump\\소중한 것.txt") }, "링크", 14, No); Is("링크 너머 파일은 담지 않음", r.Done == 0 && File.Exists(victim) && r.Why.ContainsKey(UndoBox.Stray), r.WhyText);
            Is("바로 지우기도 링크 너머는 거절", Finder.Delete(new[] { P("link\\jump\\소중한 것.txt") }) == 0 && File.Exists(victim));
            // 검사한 뒤 폴더가 링크로 바뀜
            var y = Put("link\\swap\\소중한 것.txt", 40, 30); File.Delete(y); Directory.Delete(P("link\\swap")); Junction(P("link\\swap"), outside);
            Is("그새 링크로 바뀐 폴더도 거절", UndoBox.Put(new[] { y }, "바뀜", 14, No).Done == 0 && File.Exists(victim));
            // 담은 뒤 원래 폴더가 링크로 바뀜 → 되돌리기 거절, 상자에 그대로
            var z = Put("link\\later\\돌아올 것.txt", 40, 30); UndoBox.Put(new[] { z }, "나중에 바뀜", 14, No); Directory.Delete(P("link\\later")); Junction(P("link\\later"), outside);
            var b = Last(); var q = UndoBox.Restore(b, null, null, No); Is("되돌릴 자리가 링크로 바뀌었으면 밖에 쓰지 않음", q.Done == 0 && !File.Exists(P("outside\\돌아올 것.txt")) && UndoBox.Items(b).Count == 1);
            Directory.Delete(P("link\\later")); Is("링크가 없어지면 되돌아옴", UndoBox.Restore(b, null, null, No).Done == 1 && File.Exists(z));
            // 사용자가 고른 시작 폴더가 링크인 것은 괜찮음
            var w = Put("outside\\sub\\고른 것.txt", 40, 30); Junction(P("chosen"), P("outside\\sub")); FastFs.Walk(new[] { P("chosen") }, e => { }, No);
            var ch = P("chosen\\고른 것.txt"); Is("고른 시작 폴더가 링크면 허락", UndoBox.Put(new[] { ch }, "고름", 14, No).Done == 1 && !File.Exists(w)); Is("링크를 거쳐 제자리로", UndoBox.Restore(Last(), null, null, No).Done == 1 && File.Exists(w));
            // 비우기: 상자 안 폴더에 링크가 있어도 밖은 그대로
            Directory.CreateDirectory(P("tree\\빈 것")); Junction(P("tree\\빈 것\\밖으로"), outside); Safe.DeleteTree(P("tree")); Is("통째로 지울 때 링크 너머는 그대로", !Directory.Exists(P("tree")) && File.Exists(victim));
            foreach (var j in new[] { "link\\jump", "link\\swap", "chosen" }) Directory.Delete(P(j));
        }
        static void T_BoxSpace()
        {
            var f = Put("space\\큰 것.bin", 200000, 20); UndoBox.Put(new[] { f }, "공간", 14, No); var b = Last();
            if (Safe.TestRoot2 != null)
            {
                string to = Path.Combine(Safe.TestRoot2, "꺼낸 곳"); UndoBox.FreeTest = d => 1000;
                var r = UndoBox.Restore(b, null, to, No); UndoBox.FreeTest = null;
                Is("다른 드라이브에 자리가 모자라면 시작하지 않음", r.Done == 0 && r.Why.ContainsKey(UndoBox.NoSpace) && UndoBox.Items(b).Count == 1 && !File.Exists(Path.Combine(to, "큰 것.bin")));
                var i = UndoBox.Items(b)[0]; string h = Sum(UndoBox.Inside(b, i)); r = UndoBox.Restore(b, null, to, No); string o = Path.Combine(to, "큰 것.bin"); Safe.TryStat(o, out var s);
                Is("다른 드라이브로 꺼내기: 내용 · 시간 그대로, 상자는 비워짐", r.Done == 1 && Sum(o) == h && s.Write == i.Write && s.Create == i.Create && !UndoBox.All().Any(x => x.Id == b.Id), r.WhyText);
            }
            else UndoBox.Purge(b);
            // 목록을 쓸 수 없으면 (디스크가 꽉 참 · 권한 없음) 아무것도 옮기지 않음
            var g = Put("space\\그대로.bin", 100, 20); string box = P(UndoBox.Folder), keep = box + "-keep"; Directory.Move(box, keep); File.WriteAllText(box, "폴더가 아님");
            var q = UndoBox.Put(new[] { g }, "막힘", 14, No); Is("상자를 못 만들면 그대로 둠", q.Done == 0 && File.Exists(g) && q.Why.ContainsKey(UndoBox.NoBox)); File.Delete(box); Directory.Move(keep, box);
        }
        static void T_BoxKeep()
        {
            var fs = Enumerable.Range(0, 5).Select(i => Put("keep\\" + i + ".bin", 1000, 20)).ToArray(); UndoBox.Put(fs, "기한", 3, No); var b = Last();
            UndoBox.Restore(b, new[] { UndoBox.Items(b).First(i => i.Path == fs[2]).Id }, null, No); Is("하나만 되돌리기", File.Exists(fs[2]) && !File.Exists(fs[1]) && Last().Count == 4);
            UndoBox.Extend(b, 14); b = Last(); Is("더 두기: 기한에 14일을 더함", Math.Abs((b.Until - DateTime.Now).TotalDays - 17) < 0.01);
            File.WriteAllText(Path.Combine(b.Dir, "until.txt"), DateTime.UtcNow.AddDays(-1).ToFileTimeUtc().ToString()); b = Last(); Is("기한이 지나도 저절로 없어지지 않음", b.Expired && b.Count == 4);
            UndoBox.Purge(b, new[] { UndoBox.Items(b)[0].Id }); Is("고른 것만 완전히 지우기", Last().Count == 3);
            Is("비우기는 늘어난 크기를 돌려줌", UndoBox.Purge(Last()) == 3000 && !UndoBox.All().Any(x => x.Id == b.Id));
            var d = P("keep\\빈 것\\안쪽\\더 안쪽"); Directory.CreateDirectory(d); Directory.SetLastWriteTime(P("keep\\빈 것\\안쪽"), new DateTime(2020, 1, 2, 3, 4, 5));
            UndoBox.Put(new[] { P("keep\\빈 것") }, "빈 폴더", 14, No); Is("빈 폴더 담기", !Directory.Exists(P("keep\\빈 것"))); UndoBox.Restore(Last(), null, null, No); Is("빈 폴더 되돌리기 (안쪽 시간까지)", Directory.Exists(d) && Directory.GetLastWriteTime(P("keep\\빈 것\\안쪽")) == new DateTime(2020, 1, 2, 3, 4, 5));
            var c = Put("keep\\바뀜.txt", 0, 5, "하나"); var fe = Entry(c); File.WriteAllText(c, "둘이 됨"); Is("검사 뒤 바뀐 파일은 담지 않음", UndoBox.Put(new[] { c }, "x", 14, No, null, (p, s) => Finder.Same(fe)).Why.ContainsKey(UndoBox.Changed) && File.Exists(c));
            // 옮기다 꺼진 것처럼: 목록에는 있지만 파일은 제자리
            var k1 = Put("keep\\k1.bin", 10); var k2 = Put("keep\\k2.bin", 10); UndoBox.Put(new[] { k1, k2 }, "꺼짐", 14, No); b = Last(); File.Move(UndoBox.Inside(b, UndoBox.Items(b)[1]), k2);
            var tx = File.ReadAllLines(b.List).Where(l => !l.StartsWith("end")); File.WriteAllLines(b.List, tx); b = Last(); Is("중간에 꺼진 묶음도 읽고 되돌림", b.Count == 1 && UndoBox.Restore(b, null, null, No).Done == 1 && File.Exists(k1) && File.Exists(k2));
        }
        static void T_BoxMany()
        {
            var fs = Enumerable.Range(0, 5000).Select(i => Put("many\\" + i % 50 + "\\f" + i + ".tmp", 64)).ToList(); var sw = Stopwatch.StartNew(); var r = UndoBox.Put(fs, "많이", 14, No); long a = sw.ElapsedMilliseconds; sw.Restart(); var l = UndoBox.All().First(); long b = sw.ElapsedMilliseconds; sw.Restart(); var q = UndoBox.Restore(l, null, null, No);
            Is("5,000개 담고 되돌리기", r.Done == 5000 && q.Done == 5000 && fs.All(File.Exists)); Console.WriteLine($"      담기 {a} ms · 읽기 {b} ms · 되돌리기 {sw.ElapsedMilliseconds} ms");
        }
        static void T_Cloud()
        {
            var a = Put("cloud\\보통.mp4", 3000000, 500); var c = Put("cloud\\클라우드.mp4", 3000000, 500); File.SetAttributes(c, FileAttributes.Offline);
            var l = Finder.Large(new[] { P("cloud") }, 1 << 20, 10, No); Is("클라우드 전용 파일은 큰 파일에서 빠지고 세어 둠", l.Count == 1 && l[0].Path == a && Safe.CloudSkipped == 1);
            Is("안 쓰는 파일 · 중복에서도 빠짐", Finder.Unused(new[] { P("cloud") }, 100, 1000, No).Count == 1 && Finder.Dupes(new[] { P("cloud") }, 1, No).Count == 0);
            Is("담기 · 지우기도 거절", UndoBox.Put(new[] { c }, "x", 14, No).Why.ContainsKey(UndoBox.Cloud) && Finder.Delete(new[] { c }) == 0 && File.Exists(c)); var v = Peek.Look(c, c, 500); Is("미리 열기는 내려받지 않음", v.Image == null && v.Text.Contains("클라우드"));
        }
        static FEntry Entry(string f) { FEntry r = default(FEntry); FastFs.List(Path.GetDirectoryName(f), null, e => { if (e.Path.Equals(f, StringComparison.OrdinalIgnoreCase)) r = e; }); return r; }

        // ── 정크 정리 (가짜 임시 폴더) ──
        static void T_Junk()
        {
            string temp = "Users\\tester\\AppData\\Local\\Temp"; var old = Put(temp + "\\a\\옛것.tmp", 5000, 5); var neu = Put(temp + "\\새것.tmp", 5000); var late = Put(temp + "\\검사 뒤 고침.tmp", 5000, 5); var ro = Put(temp + "\\읽기.tmp", 100, 5); File.SetAttributes(ro, FileAttributes.ReadOnly);
            Put("outside2\\밖.txt", 100, 90); Junction(P(temp, "jump"), P("outside2")); var docs = Put("Users\\tester\\Documents\\문서.docx", 100, 900);
            Is("모든 정크 위치가 시험 폴더 안", Junk.All().SelectMany(x => x.Dirs().Concat(x.Files())).All(d => d.StartsWith(R, StringComparison.OrdinalIgnoreCase)));
            var c = Junk.All().First(x => x.Id == "temp"); Junk.Scan(c, No); Is("하루 넘은 것만 찾음 · 링크 너머는 안 봄", c.Count == 3 && c.Size == 10100, c.Count + "");
            File.SetLastWriteTime(late, DateTime.Now);
            var r = Junk.Clean(c, No, null, true); Is("상자에 담기: 검사 뒤 고친 것은 남김", r.freed == 5100 && r.skipped == 1 && File.Exists(late) && File.Exists(neu) && !File.Exists(old));
            Is("되돌리면 제자리", UndoBox.Restore(Last(), null, null, No).Done == 2 && File.Exists(old) && (File.GetAttributes(ro) & FileAttributes.ReadOnly) != 0);
            Junk.Scan(c, No); r = Junk.Clean(c, No); Is("바로 지우기", r.freed == 5100 && !File.Exists(old) && !Directory.Exists(P(temp, "a")) && File.Exists(neu)); Is("밖 · 문서는 그대로", File.Exists(P("outside2\\밖.txt")) && File.Exists(docs));
            bool threw = false; try { Junk.Clean(Junk.All().First(x => x.Id == "recycle"), No); } catch (InvalidOperationException) { threw = true; } Is("시험 중에는 휴지통을 건드리지 않음", threw); Directory.Delete(P(temp, "jump"));
        }

        // ── 늘어난 곳 ──
        static Dictionary<string, (long, int)> M(params object[] v) { var d = new Dictionary<string, (long, int)>(StringComparer.OrdinalIgnoreCase); for (int i = 0; i < v.Length; i += 3) d[(string)v[i]] = (Convert.ToInt64(v[i + 1]) << 20, Convert.ToInt32(v[i + 2])); return d; }
        static void T_Growth()
        {
            var a = M(@"C:\", 1000, 9, @"C:\U", 500, 5, @"C:\U\dl", 200, 2, @"C:\U\pic", 300, 3, @"C:\old", 100, 7, @"C:\gone", 50, 1);
            var b = M(@"C:\", 1950, 9, @"C:\U", 1000, 5, @"C:\U\dl", 690, 2, @"C:\U\pic", 310, 3, @"C:\game", 800, 9, @"C:\game\pak", 700, 1, @"C:\new", 100, 7, @"C:\gone", 5, 1);
            var r = Growth.Compare(@"C:\", a, b, 20 << 20); var g = r.Rows.First(x => x.Path == @"C:\game");
            Is("늘어난 자리는 가장 깊은 폴더에", r.Rows.Any(x => x.Path == @"C:\U\dl" && x.Delta == 490L << 20) && !r.Rows.Any(x => x.Path == @"C:\U"));
            Is("새 폴더는 맨 위 하나만", g.New && g.Delta == 800L << 20 && !r.Rows.Any(x => x.Path == @"C:\game\pak"));
            Is("이름 바꾼 폴더는 늘어난 것이 아님", r.Rows.Any(x => x.Path == @"C:\new" && x.From == @"C:\old" && x.Delta == 0) && !r.Rows.Any(x => x.Path == @"C:\old"));
            Is("줄어든 곳도", r.Rows.Any(x => x.Path == @"C:\gone" && x.Delta == -45L << 20));
            Is("합이 전체 변화와 맞음 (빠짐 · 겹침 없음)", r.Rows.Sum(x => x.Delta) + r.Rest == (1950L - 1000) << 20, Kit.Size(r.Rows.Sum(x => x.Delta) + r.Rest));
            var rnd = new Random(5); for (int t = 0; t < 200; t++)
            {
                Dictionary<string, (long, int)> Rand() { var d = new Dictionary<string, (long, int)>(StringComparer.OrdinalIgnoreCase); (long, int) V(string p, int dep) { long s = rnd.Next(0, 60) << 20; int f = 1; if (dep < 4) for (int k = 0; k < 4; k++) if (rnd.Next(3) > 0) { var q = V(p.TrimEnd('\\') + "\\" + k, dep + 1); s += q.Item1; f += q.Item2; } if (s >= 1 << 20 || dep == 0) d[p] = (s, f); return (s, f); } V(@"D:\", 0); return d; }
                var x = Rand(); var y = Rand(); var q2 = Growth.Compare(@"D:\", x, y, 30 << 20); long moved = 0; if (q2.Rows.Sum(z => z.Delta) + q2.Rest + moved != q2.Now - q2.Was) { Is("무작위 나무 " + t, false); return; }
            }
            Is("무작위 나무 200개에서도 합이 맞음", true);
        }
        static void T_SnapKeep()
        {
            var now = new DateTime(2026, 12, 25, 20, 0, 0); var l = new List<Snapshots.Info>(); for (int d = 0; d < 400; d++) for (int k = 0; k < 3; k++) l.Add(new Snapshots.Info { File = d + "-" + k, At = now.AddDays(-d).AddHours(-k * 2) });
            var drop = new HashSet<Snapshots.Info>(Snapshots.Drop(l, now)); var keep = l.Where(x => !drop.Contains(x)).ToList();
            Is("솎기: 개수가 늘어나지 않음 (" + keep.Count + ")", keep.Count <= 52 && keep.Count > 35); Is("하루에 여러 번 훑어도 지난주 기록이 남음", Math.Abs((now - Snapshots.WeekBefore(keep, keep[0]).At).TotalDays - 7) < 0.6);
            Is("반년 전까지 주마다 하나", keep.Any(x => (now - x.At).TotalDays > 170) && !keep.Any(x => (now - x.At).TotalDays > 184));
            Is("비교 짝: 하루가 안 지났으면 없음", Snapshots.WeekBefore(new List<Snapshots.Info> { l[0], l[1] }, l[0]) == null);
        }
        static void T_Quiet()
        {
            Put("q\\a\\one.bin", 3 << 20); Put("q\\b\\c\\two.bin", 2 << 20); Put("q\\tiny\\x.bin", 10); string root = P("q");
            var r = Quiet.Record(root, No); var s = Snapshots.Load(Snapshots.List(root)[0]); var t = DirTree.Build(root, No);
            Is("조용한 기록 = 폴더 크기 훑기와 같은 값", r.size == t.RootNode.Size && r.files == 3 && s[root].size == r.size && s[P("q\\b")].size == 2 << 20 && !s.ContainsKey(P("q\\tiny"))); Is("기록에 남은 공간이 적힘", Snapshots.Space(Snapshots.List(root)[0]).free > 0);
            // 예전 버전 기록 (#space 줄 없음) 도 그대로 읽음
            string f = Snapshots.NewFile(root, DateTime.Now.AddDays(-7)); using (var fs = File.Create(f)) using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest)) using (var w = new StreamWriter(gz)) { w.WriteLine("#root\t" + root); w.WriteLine(root + "\t1048576\t1"); w.WriteLine(P("q\\a") + "\t1048576\t1"); }
            var g = Growth.Week(root); Is("1.8.0 기록과 비교", g != null && Math.Round(g.Days) == 7 && g.Rows.Any(x => x.Path == P("q\\a") && x.Delta == 2 << 20)); Is("예전 기록의 남은 공간은 모름", Snapshots.Space(Snapshots.List(root).Last()) == (0, 0));
            var cts = new CancellationTokenSource(); cts.Cancel(); int n = Snapshots.List(root).Count; try { Quiet.Record(root, cts.Token); } catch (OperationCanceledException) { } Is("그만두면 반쪽 기록이 남지 않음", Snapshots.List(root).Count == n && Directory.GetFiles(Path.Combine(Kit.DataDir, "snapshots"), "*.tmp").Length == 0);
        }
        static void T_Guards()
        {
            Put("g\\받은 파일\\a.bin", 3 << 20); string d = P("g\\받은 파일"); var g = Guards.Set(d + "\\", 2 << 20, " 한 달에 한 번 \"비우기\"\n "); Guards.Measure(g, No); Guards.Save(); Guards.Reload();
            g = Guards.All.Single(); Is("한도 · 까닭 저장", g.Path == d && g.Why == "한 달에 한 번 \"비우기\"" && g.Limit == 2 << 20 && g.Over); Is("재기만 하고 지우지 않음", File.Exists(P("g\\받은 파일\\a.bin")));
            g.Hist.Insert(0, (DateTime.Now.AddDays(-7), 1 << 20)); Is("지난주와의 차이", g.Week().Value.delta == 2 << 20); g.Limit = 10 << 20; Is("한도 안", !g.Over && !g.Near); g.Path = P("없는 폴더"); Guards.Measure(g, No); Is("없는 폴더는 없다고만 함", g.Missing && g.Size == 3 << 20); g.Path = d; Is("그만 지키기", Guards.Remove(d) && Guards.All.Count == 0 && Directory.Exists(d));
        }
        static void T_Forecast()
        {
            var t0 = new DateTime(2026, 11, 1); List<(DateTime, long)> S(int n, Func<int, double> gb) => Enumerable.Range(0, n).Select(i => (t0.AddDays(i), (long)(gb(i) * (1L << 30)))).ToList(); var rnd = new Random(3);
            Is("기록이 모자라면 말하지 않음", Forecast.Of(S(4, i => 100 - i)).State == "few" && Forecast.Of(S(6, i => 100 - i)).State == "few");
            var g = Forecast.Of(S(30, i => 200 - 2 * i + rnd.NextDouble())); Is("꾸준히 줄 때: 71일쯤", g.State == "ok" && g.Lo <= 72 && g.Hi >= 70 && g.Hi - g.Lo < 15, g.State + " " + g.Lo + " " + g.Hi);
            g = Forecast.Of(S(30, i => 200 - 2 * i - (i > 15 ? 80 : 0) + rnd.NextDouble())); Is("하루 크게 받아도 하루 2 GB 근처로", g.State == "ok" && g.PerDay < 6L << 30, g.State + " " + Kit.Size(g.PerDay)); Is("늘거나 그대로면 '줄지 않음'", Forecast.Of(S(30, i => 100 + i)).State == "steady" && Forecast.Of(S(30, i => 100)).State == "steady");
            Is("들쭉날쭉하면 짐작하지 않음", Forecast.Of(S(30, i => 100 - 0.2 * i + 30 * rnd.NextDouble())).State != "ok"); Forecast.Note(); Forecast.Note(); Is("하루 한 줄", File.ReadAllLines(Path.Combine(Kit.DataDir, "space.tsv")).Select(l => l.Split('\t')[1]).GroupBy(x => x).All(x => x.Count() == 1));
        }

        // ── 사진 ──
        internal static Bitmap Scene(int w, int h, int seed, float shift = 0)
        {
            var b = new Bitmap(w, h, PixelFormat.Format24bppRgb); var r = new Random(seed);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; using (var br = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(60 + r.Next(120), 120 + r.Next(80), 200), Color.FromArgb(30 + r.Next(90), 90, 50 + r.Next(60)), 70f + r.Next(60))) g.FillRectangle(br, 0, 0, w, h);
                for (int i = 0; i < 60; i++) { float x = (float)(r.NextDouble() + shift) * w, y = (float)r.NextDouble() * h, s = (float)(0.02 + r.NextDouble() * 0.16) * w; using (var br = new SolidBrush(Color.FromArgb(r.Next(20, 235), r.Next(20, 235), r.Next(20, 235)))) if (i % 2 == 0) g.FillEllipse(br, x, y, s, s); else g.FillRectangle(br, x, y, s, s * 0.6f); }
            }
            return b;
        }
        internal static Bitmap Blur(Bitmap src, int k) { using (var s = new Bitmap(src, Math.Max(1, src.Width / k), Math.Max(1, src.Height / k))) { var o = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(o)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(s, new Rectangle(0, 0, o.Width, o.Height)); } return o; } }
        internal static void Jpg(Bitmap b, string f, long q, DateTime? taken = null, int orient = 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f)); var enc = ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg"); var ps = new EncoderParameters(1); ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, q);
            void Prop(int id, short type, byte[] v) { var p = (PropertyItem)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PropertyItem)); p.Id = id; p.Type = type; p.Value = v; p.Len = v.Length; b.SetPropertyItem(p); }
            if (taken != null) Prop(0x9003, 2, Encoding.ASCII.GetBytes(taken.Value.ToString("yyyy:MM:dd HH:mm:ss") + "\0")); if (orient > 0) Prop(0x0112, 3, BitConverter.GetBytes((ushort)orient)); b.Save(f, enc, ps);
        }
        static void T_Photos()
        {
            string d = P("photo"); var t = new DateTime(2026, 5, 5, 10, 0, 0);
            using (var a = Scene(1600, 1200, 11)) { Jpg(a, d + "\\크기\\원본.jpg", 92); using (var s = new Bitmap(a, 800, 600)) Jpg(s, d + "\\크기\\작은 것.jpg", 90); }
            using (var a = Scene(1600, 1200, 12)) { Jpg(a, d + "\\압축\\좋음.jpg", 95); Jpg(a, d + "\\압축\\많이 압축.jpg", 40); }
            for (int i = 0; i < 3; i++) using (var a = Scene(1600, 1200, 13, i * 0.004f)) { if (i == 1) Jpg(a, d + "\\연사\\b1.jpg", 92, t.AddSeconds(i)); else using (var b = Blur(a, 6)) Jpg(b, d + "\\연사\\b" + i + ".jpg", 92, t.AddSeconds(i)); }
            for (int i = 0; i < 2; i++) using (var a = Scene(1600, 1200, 14, i * 0.004f)) Jpg(a, d + "\\비슷\\c" + i + ".jpg", 92, t.AddSeconds(i));
            using (var a = Scene(1200, 900, 15)) { Jpg(a, d + "\\돌림\\바로.jpg", 92); a.RotateFlip(RotateFlipType.Rotate270FlipNone); Jpg(a, d + "\\돌림\\돌려 저장.jpg", 80, null, 6); }
            using (var a = Scene(800, 600, 16)) { Jpg(a, d + "\\키움\\작지만 또렷.jpg", 92); using (var u = Blur(new Bitmap(a, 1600, 1200), 8)) Jpg(u, d + "\\키움\\억지로 키움.jpg", 92); }
            for (int i = 0; i < 6; i++) using (var a = Scene(1000, 750, 100 + i)) Jpg(a, d + "\\다른\\" + i + ".jpg", 90);
            using (var a = new Bitmap(500, 500)) { using (var g = Graphics.FromImage(a)) g.Clear(Color.White); a.Save(P("photo\\다른\\흰.bmp"), ImageFormat.Bmp); a.Save(P("photo\\다른\\흰2.bmp"), ImageFormat.Bmp); } File.WriteAllBytes(P("photo\\깨짐.jpg"), new byte[20000]); File.WriteAllBytes(P("photo\\못 읽음.heic"), new byte[20000]);
            var gs = Photos.Find(new[] { d }, 6, No); PhotoGroup G(string dir) => gs.FirstOrDefault(g => g.Photos.All(p => p.File.Path.Contains("\\" + dir + "\\"))); string B(string dir) => G(dir) == null ? "묶음 없음" : G(dir).Best == null ? null : Path.GetFileName(G(dir).Best.File.Path);
            Is("묶음 6개, 다른 사진은 안 묶임", gs.Count == 6 && G("다른") == null, string.Join(" | ", gs.Select(g => string.Join(",", g.Photos.Select(p => Path.GetFileName(p.File.Path))))));
            Is("크기만 다름 → 가장 큰 것", G("크기")?.SamePicture == true && B("크기") == "원본.jpg", B("크기")); Is("압축만 다름 → 덜 압축된 것", B("압축") == "좋음.jpg", B("압축")); Is("연사 → 또렷한 것", G("연사")?.Photos.Count == 3 && !G("연사").SamePicture && B("연사") == "b1.jpg", B("연사"));
            Is("비슷비슷하면 추천하지 않음", G("비슷") != null && B("비슷") == null && G("비슷").Reason.Length > 0, B("비슷")); Is("옆으로 돌려 저장한 사진도 알아봄", G("돌림")?.Photos.Count == 2); Is("키우기만 한 사진은 추천하지 않음", G("키움") != null && B("키움") == null, B("키움"));
            Is("읽지 못한 사진 수", Photos.Unread == 2, Photos.Unread + ""); foreach (var g in gs) Console.WriteLine("      " + string.Join(" · ", g.Photos.Select(p => Path.GetFileName(p.File.Path) + " " + p.Sharp.ToString("0"))) + " → " + (g.Best == null ? "-" : Path.GetFileName(g.Best.File.Path)));
        }

        // ── 미리 열기 ──
        static void T_Peek()
        {
            string Look(string f) { using (var v = Peek.Look(f, f, 400)) return v.Kind + "|" + v.Text + (v.Image != null ? "|img" : ""); }
            Is("UTF-8 글", Look(Put("p\\글.txt", 0, 0, "첫 줄\n둘째 줄")).Contains("첫 줄\r\n둘째")); File.WriteAllBytes(P("p\\옛글.txt"), Encoding.GetEncoding(949).GetBytes("오래된 한글 문서")); Is("CP949 글", Look(P("p\\옛글.txt")).Contains("오래된 한글"));
            File.WriteAllText(P("p\\큰글.log"), new string('가', 100000)); Is("큰 글은 앞부분만 (잘린 글자 없음)", Look(P("p\\큰글.log")).EndsWith("…") && !Look(P("p\\큰글.log")).Contains("\uFFFD"));
            using (var z = System.IO.Compression.ZipFile.Open(P("p\\묶음.zip"), System.IO.Compression.ZipArchiveMode.Create)) { using (var w = new StreamWriter(z.CreateEntry("안/사진.jpg").Open())) w.Write("x"); } Is("zip 안의 목록", Look(P("p\\묶음.zip")).Contains("안/사진.jpg"));
            File.WriteAllBytes(P("p\\가짜.zip"), new byte[500]); Is("깨진 zip 도 멈추지 않음", Look(P("p\\가짜.zip")).Contains("깨졌")); using (var a = Scene(900, 600, 3)) Jpg(a, P("p\\그림.jpg"), 90, null, 6); using (var v = Peek.Look(P("p\\그림.jpg"), P("p\\그림.jpg"), 300)) Is("그림 (방향 반영 · 줄여서)", v.Image != null && v.Image.Height == 300 && v.Image.Width == 200 && v.Kind == "600 × 900", v.Kind);
            var bin = Put("p\\덩어리.bin", 9000); Is("모르는 종류", Look(bin).Contains("볼 수 없는")); Safe.TryStat(bin, out var s0); Look(bin); Safe.TryStat(bin, out var s1); Is("파일을 바꾸지 않음", s0.Write == s1.Write && s0.Attr == s1.Attr); Is("실행되는 파일은 열지 않음", Peek.Runnable("a.EXE") && Peek.Runnable("b.lnk") && Peek.Runnable("c.js") && !Peek.Runnable("d.txt")); Is("없는 파일", Look(P("p\\없음")).Contains("없습니다"));
        }
        static void T_Treemap()
        {
            var rnd = new Random(1); bool ok = true; for (int t = 0; t < 100; t++) { var v = Enumerable.Range(0, rnd.Next(1, 40)).Select(i => rnd.Next(5) == 0 ? 0.0 : rnd.NextDouble() * 1000).ToList(); if (v.Sum() <= 0) continue; var r = Treemap.Layout(v, new RectangleF(5, 5, 800, 500)); double a = 400000 / v.Sum(); for (int i = 0; i < v.Count; i++) { if (Math.Abs(r[i].Width * r[i].Height - v[i] * a) > 2 + v[i] * a * 0.01 || r[i].Right > 806 || r[i].Bottom > 506) ok = false; for (int j = 0; j < i; j++) { var q = RectangleF.Intersect(r[i], r[j]); if (q.Width > 0.1 && q.Height > 0.1) ok = false; } } }
            Is("네모 넓이 = 크기, 겹치거나 넘치지 않음", ok);
        }
        static void T_Settings()
        {
            Kit.Set("delete.how", null); Kit.Set("delete.recycle", null); Is("예전부터 쓰던 사람: 휴지통 그대로", MainForm.How == "recycle"); Kit.Set("delete.recycle", false); Is("예전에 바로 삭제를 고른 사람: 그대로", MainForm.How == "direct"); MainForm.How = "box"; Is("새로 고르면 그것", MainForm.How == "box"); Kit.Set("delete.how", null); Kit.Set("delete.recycle", null);
        }
        static string Cli_(params string[] a)
        {
            var o = Console.Out; var e = Console.Error; var w = new StringWriter(); typeof(Cli).GetField("_attached", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, true); Console.SetOut(w); Console.SetError(w); Cli.Json = false; Cli.Yes = false;
            try { int c = (int)typeof(Program).GetMethod("CliMain", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { a }); return c + "|" + w; } finally { Console.SetOut(o); Console.SetError(e); }
        }
        static void T_Cli()
        {
            var j = Put("Users\\tester\\AppData\\Local\\Temp\\cli.tmp", 2000, 9); var r = Cli_("junk", "--clean", "--only", "temp", "--box", "-y", "--json"); Is("junk --box", r.StartsWith("0|") && r.Contains("\"boxed\"") && !File.Exists(j), r);
            string id = Last().Id; Is("undo 목록", Cli_("undo").Contains(id)); r = Cli_("undo", "restore", id, "--json"); Is("undo restore", r.StartsWith("0|") && File.Exists(j), r); Is("undo: 없는 묶음", Cli_("undo", "restore", "x").StartsWith("2|"));
            string d = P("cg"); Put("cg\\a.bin", 3 << 20); r = Cli_("guard", "add", d, "--limit", "2M", "--why", "시험"); Is("guard add", r.StartsWith("0|") && r.Contains("넘음"), r); Is("guard check 종료 코드 3", Cli_("guard", "check").StartsWith("3|")); Is("guard remove", Cli_("guard", "remove", d).StartsWith("0|")); Is("grow --record", Cli_("grow", d, "--record").StartsWith("0|"));
            Is("similar 는 실험실 없이", Cli_("similar", P("photo"), "--json").Contains("\"suggested\""));
        }

        /// <summary>읽기만 하는 비용 재기 (기록은 포터블 data 폴더에)</summary>
        static int ScanCost(string root)
        {
            for (int i = 0; i < 2; i++)
            {
                var p = Process.GetCurrentProcess(); GetProcessIoCounters(p.Handle, out var a); var c0 = p.TotalProcessorTime; var sw = Stopwatch.StartNew(); (long size, int files) r = (0, 0); var th = new Thread(() => r = Quiet.Record(root, No, i == 0)); th.Start(); th.Join(); sw.Stop(); p.Refresh(); GetProcessIoCounters(p.Handle, out var b);
                var f = Snapshots.List(Path.GetFullPath(root))[0]; Console.WriteLine($"{(i == 0 ? "background" : "normal")}: {sw.Elapsed.TotalSeconds:0.0} s, cpu {(p.TotalProcessorTime - c0).TotalSeconds:0.0} s, files {r.files:N0}, size {Kit.Size(r.size)}, own reads {Kit.Size(b.R - a.R)} other {Kit.Size(b.O - a.O)}, peak ws {Kit.Size(p.PeakWorkingSet64)}, record {Kit.Size(new FileInfo(f.File).Length)}"); Thread.Sleep(1100);
            }
            var s = Stopwatch.StartNew(); var l = Snapshots.Load(Snapshots.List(Path.GetFullPath(root))[0]); long ms = s.ElapsedMilliseconds; s.Restart(); Growth.Compare(Path.GetFullPath(root), l, l); Console.WriteLine($"load {ms} ms, {l.Count:N0} folders, compare {s.ElapsedMilliseconds} ms"); return 0;
        }
        struct IO { public ulong a, b, c; public long R, W, O; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out IO c);
    }
}
