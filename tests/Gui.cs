// 보이지 않는 데스크톱에서만: 화면 찍기(지어낸 예시) · 실제 창 시험 · 시작 시간 재기
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NowKit;

namespace StoraNow
{
    static partial class Tests
    {
        static int Gui(string[] a)
        {
            if (a[0] == "shot") return Shots(a);
            if (a[0] == "flow") return Flow(a[1]);
            if (a[0] == "idle") return Idle(a[1]);
            return 2;
        }
        /// <summary>gui shot 만들 폴더 [페이지,…] [--en --dlg --themes … --size … --scale …] [--labs] [--view n]</summary>
        static int Shots(string[] a)
        {
            R = Path.Combine(a[1], "made"); Safe.TestRoot = R; Kit.Set("update.auto", false); Kit.Set("firstrun.done", true); Kit.Set("lang", a.Contains("--en") ? "en" : "ko"); I18n.Init(Kit.Get("lang")); bool labs = a.Contains("--labs"); foreach (var l in new[] { "forecast", "travel" }) Kit.Set("lab." + l, labs);
            if (a.Contains("--dlg"))
            {
                Directory.CreateDirectory(R); var t = new DateTime(2026, 5, 5, 14, 20, 0); string d = Path.Combine(R, "Pictures", "Jeju");
                if (!Directory.Exists(d)) { for (int i = 0; i < 3; i++) using (var s = Scene(1600, 1200, 21, i * 0.004f)) { if (i == 1) Jpg(s, d + "\\IMG_204" + i + ".jpg", 92, t.AddSeconds(i)); else using (var b = Blur(s, 7)) Jpg(b, d + "\\IMG_204" + i + ".jpg", 92, t.AddSeconds(i)); } for (int i = 0; i < 2; i++) using (var s = Scene(1600, 1200, 22, i * 0.004f)) Jpg(s, d + "\\IMG_205" + i + ".jpg", 92, t.AddMinutes(9).AddSeconds(i)); }
                MainForm.DemoPhotos = Photos.Find(new[] { d }, 6, No).OrderByDescending(g => g.Best != null).ToList();
                Put("made\\회의 메모.txt", 0, 0, "10월 회의\r\n\r\n- 사진 정리는 이번 주까지\r\n- 옛 녹화본은 외장 드라이브로\r\n"); string tx = Path.Combine(R, "made\\회의 메모.txt"), bin = Path.Combine(R, "clip.mkv"); File.WriteAllBytes(bin, new byte[] { 0x1A, 0x45, 0xDF, 0xA3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
                PeekForm.Entry E(string name, string real, string info) => new PeekForm.Entry { Name = name, Real = real, Info = info }; MainForm.DemoPeek = new List<PeekForm.Entry> { E(@"C:\Users\minji\Pictures\Jeju\IMG_2041.jpg", d + "\\IMG_2041.jpg", "4.8 MB · 2026-05-05"), E(@"C:\Users\minji\Documents\회의 메모.txt", tx, "1 KB · 2026-10-02"), E(@"C:\Users\minji\Videos\clip.mkv", bin, "2.1 GB · 2025-01-09") };
            }
            if (labs) FakeRecords();
            int vi = Array.IndexOf(a, "--view"); DevShot.Run(a, () => { MainForm.DemoData(); if (vi > 0) MainForm._mapView = int.Parse(a[vi + 1]); return new MainForm(); }, (f, k) => { int si = Array.IndexOf(a, "--scroll"); if (si > 0) foreach (var p in All(f).OfType<Panel>().Where(p => p.AutoScroll)) p.AutoScrollPosition = new Point(0, int.Parse(a[si + 1])); });
            return 0;
        }
        static IEnumerable<Control> All(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in All(x)) yield return y; } }
        static void FakeRecords()
        {
            string dir = Path.Combine(Kit.DataDir, "snapshots"); if (Directory.Exists(dir)) Directory.Delete(dir, true); string u = @"C:\Users\minji"; long G = 1L << 30;
            for (int i = 0; i < 8; i++)
            {
                var m = new Dictionary<string, long> { [@"C:\Windows"] = 26 * G, [@"C:\Windows\WinSxS"] = 12 * G, [@"C:\Windows\System32"] = 8 * G, [@"C:\Program Files"] = (90 + (i > 4 ? 40 : 0)) * G, [@"C:\Program Files\Steam"] = (78 + (i > 4 ? 40 : 0)) * G, [@"C:\Program Files\Adobe"] = 9 * G, [@"C:\ProgramData"] = 7 * G, [u + @"\Videos"] = (30 + 8 * i) * G, [u + @"\Pictures"] = 22 * G, [u + @"\Downloads"] = (10 + 2 * i - (i > 5 ? 9 : 0)) * G, [u + @"\AppData"] = (20 + i) * G };
                m[u] = m.Where(x => x.Key.StartsWith(u + "\\")).Sum(x => x.Value) + G; m[@"C:\Users"] = m[u] + G; m[@"C:\"] = m[@"C:\Windows"] + m[@"C:\Program Files"] + m[@"C:\ProgramData"] + m[@"C:\Users"] + 2 * G; long total = 465 * G, free = total - m[@"C:\"] - 24 * G;
                using (var fs = File.Create(Snapshots.NewFile(@"C:\", DateTime.Now.AddDays(-7 * (7 - i)).AddMinutes(-5)))) using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest)) using (var w = new StreamWriter(gz)) { w.WriteLine("#root\tC:\\"); w.WriteLine("#space\t" + total + "\t" + free); foreach (var x in m) w.WriteLine(x.Key + "\t" + x.Value + "\t1"); }
            }
        }
        /// <summary>켜서 첫 화면까지 걸린 시간 · 20초 쉬는 동안의 메모리와 CPU → 파일로</summary>
        static int Idle(string outFile)
        {
            Kit.Set("update.auto", false); Kit.Set("firstrun.done", true); Kit.Set("boot.off", true); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); I18n.Init("ko"); Kit.ApplyTheme(); var p = Process.GetCurrentProcess();
            var f = new MainForm(); double shown = 0; f.Shown += (s, e) => f.BeginInvoke(new Action(() => shown = (DateTime.Now - p.StartTime).TotalMilliseconds)); f.Show(); var end = DateTime.Now.AddSeconds(6); while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(10); }
            p.Refresh(); var c = p.TotalProcessorTime; var tm = new System.Windows.Forms.Timer { Interval = 20000 }; tm.Tick += (s, e) => { p.Refresh(); File.AppendAllText(outFile, $"start {shown:0} ms  ws {p.WorkingSet64 >> 20} MB  private {p.PrivateMemorySize64 >> 20} MB  idle cpu {(p.TotalProcessorTime - c).TotalMilliseconds / 200:0.00} %" + Environment.NewLine); Environment.Exit(0); }; tm.Start(); Application.Run(f); return 0;
        }

        // ── 진짜 창으로 처음부터 끝까지 (시험 폴더 안에서만). 결과는 <폴더>.log ──
        static MainForm F; static readonly List<string> Said = new List<string>();
        static void Pump(int ms) { var end = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < end) { Application.DoEvents(); Thread.Sleep(10); } }
        static void Press(Control c) => typeof(Control).GetMethod("InvokeOnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(c, new object[] { c, EventArgs.Empty });
        static NowKit.UI.TButton Button(Control at, string text) => All(at).OfType<NowKit.UI.TButton>().FirstOrDefault(b => b.Text == text && b.Visible);
        /// <summary>누르고, 그 뒤에 뜨는 창마다 정해 둔 것을 누름 ("체크:글" = 스위치 · 동그라미를 켬)</summary>
        static void Do(string button, params string[] then)
        {
            var q = new Queue<string>(then); Form last = null; int since = 0; var tm = new System.Windows.Forms.Timer { Interval = 120 };
            tm.Tick += (s, e) =>
            {
                var d = Application.OpenForms.Cast<Form>().LastOrDefault(x => x != F && x.Visible); if (d == null) return; if (d != last) { last = d; since = Environment.TickCount; Said.Add(string.Join(" / ", All(d).OfType<Label>().Select(l => l.Text))); }
                if (q.Count == 0) { if (Environment.TickCount - since > 15000) { Is("기다리지 않은 창: " + Said.Last(), false); d.Close(); } return; }
                string w = q.Peek(); if (w.StartsWith("체크:")) { var c = All(d).OfType<NowKit.UI.TCheck>().FirstOrDefault(x => x.Text == I18n.T(w.Substring(3))); if (c != null) { q.Dequeue(); c.Checked = true; } return; }
                var b = Button(d, w); if (b != null && b.Enabled) { q.Dequeue(); Press(b); }
            };
            tm.Start(); var bt = Button(F, button); if (bt == null || !bt.Enabled) { Is("버튼이 눌림: " + button, false, bt == null ? "없음" : "꺼져 있음"); tm.Dispose(); return; }
            Press(bt); var end = DateTime.Now.AddSeconds(15); while (DateTime.Now < end && (q.Count > 0 || Application.OpenForms.Cast<Form>().Any(x => x != F && x.Visible))) Pump(50); Pump(300); tm.Dispose(); if (q.Count > 0) Is("창이 차례대로 뜸: " + button, false, "남은 것 " + string.Join(",", q));
        }
        static NowKit.UI.TList List_ => All(F).OfType<NowKit.UI.TList>().First(l => l.Visible);
        static void Field(string n, object v) => typeof(MainForm).GetField(n, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, v);
        static int Flow(string dir)
        {
            R = Path.GetFullPath(dir); if (Directory.Exists(R)) return 2; Directory.CreateDirectory(R); Safe.TestRoot = R; var o = new StreamWriter(R + ".log") { AutoFlush = true }; Console.SetOut(o);
            Kit.Set("update.auto", false); Kit.Set("firstrun.done", true); Kit.Set("delete.how", null); Kit.Set("dupes.min", 0); Kit.Set("large.min", 0); Kit.Set("lang", "ko"); Guards.Reload(new List<Guards.Guard>());
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); I18n.Init("ko"); Kit.ApplyTheme();
            try
            {
                var a = Put("files\\큰 것.bin", 3 << 20, 30); var b = Put("files\\중간.bin", 2 << 20, 30); var c1 = Put("files\\dup\\원본.txt", 0, 60, new string('x', 5000)); var c2 = Put("files\\dup\\복사본.txt", 0, 30, new string('x', 5000)); Directory.CreateDirectory(P("files\\텅 빔\\안쪽"));
                var tmp = Put("Users\\tester\\AppData\\Local\\Temp\\찌꺼기.tmp", 40000, 9);
                Field("_customRoot", P("files")); Field("_rangeSel", -2); F = new MainForm(); F.Show(); Pump(1500);
                F.ShowPage("large"); Do("검사"); Is("큰 파일 검사", List_.Rows.Count >= 2, List_.Rows.Count + "");
                foreach (var r in List_.Rows) r.Checked = ((FEntry)r.Tag).Path == a || ((FEntry)r.Tag).Path == b; Check(); Do("선택 지우기", "체크:되돌림 상자에 담기", "이대로 지우기");
                Is("상자로 감", !File.Exists(a) && !File.Exists(b) && UndoBox.All().Count == 1); Is("고른 방법을 기억", MainForm.How == "box"); Do("되돌리기", "확인"); Is("띠에서 바로 되돌리기", File.Exists(a) && File.Exists(b) && UndoBox.All().Count == 0);
                Do("검사"); foreach (var r in List_.Rows) r.Checked = ((FEntry)r.Tag).Path == a; Check(); Do("선택 지우기", "미리 열기", "체크:지우지 않고 남기기", "다 봤습니다"); Is("미리 보며 모두 빼면 아무것도 안 지움", File.Exists(a) && UndoBox.All().Count == 0);
                Do("선택 지우기", "이대로 지우기"); F.ShowPage("undo"); Pump(700); Is("상자 페이지에 보임", List_.Rows.Any(r => r.Tag is UndoBox.Item i && i.Path == a)); Do("더 두기"); Is("더 두기", (UndoBox.All()[0].Until - DateTime.Now).TotalDays > 27); Do("완전히 지우기…", "취소"); Is("비우기 취소", UndoBox.All().Count == 1); Do("완전히 지우기…", "완전히 지우기"); Pump(500); Is("비우기", UndoBox.All().Count == 0 && Said.Last(x => x.Contains("완전히")).Contains("3.00 MB"));
                F.ShowPage("dupes"); Do("검사"); Do("자동 선택"); Is("중복: 하나는 남김", List_.CheckedRows.Count() == 1); File.WriteAllText(c1, "그새 바뀜"); File.WriteAllText(c2 + "x", ""); Do("선택 지우기", "확인"); Is("남길 파일이 바뀌었으면 지우지 않음", File.Exists(c2));
                F.ShowPage("empty"); Do("검사"); Do("모두 선택"); Do("선택 지우기", "상자에 담기"); Is("빈 폴더도 상자로", !Directory.Exists(P("files\\텅 빔"))); Do("되돌리기", "확인"); Is("빈 폴더 되돌리기", Directory.Exists(P("files\\텅 빔\\안쪽")));
                F.ShowPage("junk"); Do("검사"); Do("정리", "체크:바로 지우지 않고 되돌림 상자에 먼저 담기", "정리", "확인"); Is("정크를 상자에", !File.Exists(tmp) && UndoBox.All().Any(x => x.Why.StartsWith("정크"))); Is("확보한 공간을 부풀리지 않음", Said.Last().Contains("상자를 비워야"), Said.Last());
                F.ShowPage("undo"); Pump(700); Do("되돌리기", "확인"); Is("정크 되돌리기", File.Exists(tmp));
                Guards.Set(P("files"), 1 << 20, "시험"); F.ShowPage("home"); Do("지금 다시 재기"); Pump(500); Is("폴더 지킴이: 한도 넘음이 맨 위에", Guards.All[0].Over && All(F).OfType<Label>().Any(l => l.Text.Contains("넘음"))); Do("무엇이 늘었나"); Pump(300); Is("늘어난 곳: 기록이 하나뿐이면 그렇게 말함", All(F).OfType<Label>().Any(l => l.Text.StartsWith("비교할 예전 기록이 없습니다"))); Guards.Remove(P("files"));
                // 닮은 사진: 추천이 분명한 묶음 → 추천만 남기고 상자로
                var t0 = new DateTime(2026, 5, 5, 10, 0, 0); for (int i = 0; i < 3; i++) using (var pic = Scene(1200, 900, 31, i * 0.004f)) { if (i == 1) Jpg(pic, P("files\\pic\\p1.jpg"), 92, t0.AddSeconds(1)); else using (var bl = Blur(pic, 7)) Jpg(bl, P("files\\pic\\p" + i + ".jpg"), 92, t0.AddSeconds(i)); }
                F.ShowPage("dupes"); Do("닮은 사진 고르기…", "닫기"); Is("고르지 않고 닫으면 그대로", Directory.GetFiles(P("files\\pic")).Length == 3);
                Do("닮은 사진 고르기…", "추천만 남기기", "고른 사진 지우기…", "이대로 지우기"); Is("추천한 또렷한 사진만 남음", Directory.GetFiles(P("files\\pic")).Select(Path.GetFileName).SequenceEqual(new[] { "p1.jpg" })); Do("되돌리기", "확인"); Is("사진 되돌리기", Directory.GetFiles(P("files\\pic")).Length == 3);
                // 시간 여행
                FakeRecords(); Kit.Set("lab.travel", true); MainForm._mapView = 4; Field("_mapDir", "C:\\"); F.ShowPage("map"); Pump(800); var tv = All(F).OfType<TravelView>().FirstOrDefault(); Is("시간 여행이 뜸", tv != null); var sl = All(tv).OfType<NowKit.UI.TSlider>().First(); string St() => string.Join("|", All(F).OfType<Label>().Select(l => l.Text)); Is("마지막 기록부터", sl.Value == 7 && St().Contains("317 GB"), St());
                sl.Value = 0; Pump(500); Is("처음 기록으로", St().Contains("209 GB") && !St().Contains("바로 앞 기록보다"), St()); for (int i = 1; i < 8; i++) sl.Value = i; Pump(700); Is("빨리 넘겨도 마지막 것이 보임", St().Contains("317 GB"), St()); Kit.Set("lab.travel", false); MainForm._mapView = 0;
                Is("아무것도 시험 폴더 밖으로 나가지 않음", UndoBox.All().All(x => x.Dir.StartsWith(R)));
            }
            catch (Exception ex) { Is("흐름", false, ex.ToString()); }
            Console.WriteLine(_bad == 0 ? "ALL PASS " + _ok : _bad + " FAIL / " + (_ok + _bad)); foreach (var s in Said) Console.WriteLine("   " + s.Replace("\n", " ")); Environment.Exit(_bad == 0 ? 0 : 1); return 0;
        }
        static void Check() => typeof(NowKit.UI.TList).GetField("CheckedChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(List_).GetType().GetMethod("Invoke").Invoke(typeof(NowKit.UI.TList).GetField("CheckedChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(List_), null);
    }
}
