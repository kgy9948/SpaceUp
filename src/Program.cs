using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace StoraNow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "SpaceUp", OldNames = new[] { "StoraNow" }, Repo = "kgy9948/SpaceUp", Brand = Color.FromArgb(0x2C, 0x7A, 0x2E), BrandDark = Color.FromArgb(0x3E, 0xAB, 0x40),
                DescKo = "저장 공간 정리", DescEn = "Storage cleaner",
                UpdateKo = "정리하던 결과 목록은 사라지니, 지울 파일을 고르는 중이라면 마친 뒤 업데이트하세요.",
                UpdateEn = "Scan results are not kept, so finish choosing what to clean before you update.",
                NeedsAdmin = true, ExtraThemes = false, Cli = true,
            };
            if (Updater.HandleApplyUpdate(args)) return 0;
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.DemoData(); return new MainForm(); }); return 0; }
            if (args.Length >= 2 && args[0] == "--shot-firstrun") { FirstRun.Shots(args[1], args.Contains("--en")); return 0; }
            if (args.Length >= 2 && args[0] == "--test-firstrun") return FirstRun.SelfTest(args[1]);
            if (args.Length > 0 && !args[0].StartsWith("--")) return CliMain(args);
            if (args.Length > 0 && args[0] == "--labs-revert") return LabsRevertQuiet();
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?")) return CliMain(new[] { "help" });
            if (Kit.ElevateIfNeeded(args)) return 0;
            if (!Kit.SingleInstance()) return 0;
            FirstRun.MarkExistingUser();
            Kit.RunGui(() => new MainForm());
            return 0;
        }

        // ── CLI ──
        static long ParseSize(string s, long def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            s = s.Trim().ToUpperInvariant().Replace("B", "");
            long mul = 1;
            if (s.EndsWith("K")) mul = 1L << 10; else if (s.EndsWith("M")) mul = 1L << 20; else if (s.EndsWith("G")) mul = 1L << 30; else if (s.EndsWith("T")) mul = 1L << 40;
            s = s.TrimEnd('K', 'M', 'G', 'T');
            return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? (long)(v * mul) : def;
        }
        static string[] Roots(List<string> a) => a.Count > 0 ? a.Select(Path.GetFullPath).ToArray() : Finder.UserFolders;

        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv);
            string cmd = a[0].ToLowerInvariant(); a.RemoveAt(0);
            var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (s, e) => { e.Cancel = true; cts.Cancel(); };
            try
            {
                switch (cmd)
                {
                    case "drives": return Drives();
                    case "junk": return JunkCmd(a, cts.Token);
                    case "large": return FilesCmd(a, false, cts.Token);
                    case "unused": return FilesCmd(a, true, cts.Token);
                    case "dupes": return DupesCmd(a, cts.Token);
                    case "size": return SizeCmd(a, cts.Token);
                    case "tree": return TreeCmd(a, cts.Token);
                    case "programs": return ProgramsCmd();
                    case "empty": return EmptyCmd(a, cts.Token);
                    case "exclude": return ExcludeCmd(a);
                    case "undo": return UndoCmd(a, cts.Token);
                    case "grow": return GrowCmd(a, cts.Token);
                    case "guard": return GuardCmd(a, cts.Token);
                    case "similar": return SimilarCmd(a, cts.Token);
                    case "compress": return CompressCmd(a, cts.Token);
                    case "labs": return LabsCmd(a);
                    case "update": return Updater.Command(a);
                    case "version": Cli.Out("SpaceUp " + Kit.Version); return 0;
                    case "help": case "-h": case "--help": case "/?": Help(); return 0;
                    default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
                }
            }
            catch (OperationCanceledException) { Cli.ProgressEnd(); Cli.Err("취소했습니다."); return 130; }
            catch (Exception ex) { Cli.ProgressEnd(); Cli.Err(ex.GetBaseException().Message); return 1; }
        }

        static void Help()
        {
            Cli.Out("SpaceUp " + Kit.Version + " — " + I18n.T("저장 공간 정리"));
            Cli.Out("");
            Cli.Out(I18n.T("사용법: spaceup <명령> [옵션] [--json] [-q] [-y]"));
            Cli.Out("");
            foreach (var (u, d) in new[] {
                ("drives", "드라이브별 사용량"),
                ("junk [--clean] [--only a,b] [--all] [--box]", "정크 검사 (--clean: 정리, --all: 기본 해제 항목 포함, --box: 지우지 않고 되돌림 상자에 담기)"),
                ("large [DIR…] [--min 100M] [--top 50]", "큰 파일"),
                ("unused [DIR…] [--days 365] [--min 10M] [--access]", "오래 안 쓴 파일 (--access: 접근 시간도 따짐)"),
                ("dupes [DIR…] [--min 1M]", "중복 파일 묶음"),
                ("size <DIR> [--top 20]", "하위 폴더 크기"),
                ("tree <DIR> [--depth 2] [--min 100M] [--compare] [--types] [--files 20]", "폴더 나무 (할당 크기 · 폴더 수 · 예전 스냅숏과 비교 · 파일 종류 · 큰 파일)"),
                ("programs", "설치된 프로그램 크기 · 마지막 사용"),
                ("empty [폴더...] [--delete] [--box]", "빈 폴더 찾기 (--delete: 휴지통으로, --box: 되돌림 상자로)"),
                ("undo [restore|purge|keep ID] [--to DIR]", "되돌림 상자 보기 · 되돌리기 (--to: 다른 폴더에 꺼내기) · 완전히 지우기 · 더 두기"),
                ("grow [DIR] [--record]", "지난주 기록과 비교해 늘어난 폴더 (--record: 먼저 지금 크기를 기록)"),
                ("guard [add DIR --limit 20G --why \"...\" | remove DIR | check]", "폴더 지킴이: 한도와 까닭 (check: 다시 재고, 넘은 폴더가 있으면 종료 코드 3)"),
                ("exclude [add|remove DIR]", "검사에서 뺄 폴더 보기 · 더하기 · 빼기"),
                ("similar [DIR…] [--dist 6]", "닮은 사진 묶음과 추천 한 장 (지우지 않음)"),
                ("compress <DIR> [--lzx] [--undo]", "🧪 폴더 NTFS 압축 · 풀기 (실험실에서 켜야 함)"),
                ("labs [revert]", "🧪 실험실 시스템 튜닝 상태 · 바꾼 Windows 값을 모두 원래대로 되돌리기") })
            { Cli.Out("  " + u); Cli.Out("      " + I18n.T(d)); }
            Cli.Out("");
            Cli.Out(I18n.T("폴더를 주지 않으면 내 폴더(바탕 화면 · 문서 · 받은 파일 · 사진 · 동영상 · 음악)를 검사합니다."));
            Cli.Out(I18n.T("정크 정리 항목 이름: ") + string.Join(", ", Junk.All().Select(c => c.Id)));
        }

        static int Drives()
        {
            var ds = DriveInfo.GetDrives().Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)).ToList();
            if (Cli.Json) { Cli.JsonOut(ds.Select(d => new Dictionary<string, object> { ["name"] = d.Name, ["label"] = d.VolumeLabel, ["format"] = d.DriveFormat, ["total"] = d.TotalSize, ["free"] = d.AvailableFreeSpace }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("드라이브"), I18n.T("이름"), I18n.T("전체"), I18n.T("사용"), I18n.T("남음"), "%" },
                ds.Select(d => (IList<string>)new[] { d.Name, d.VolumeLabel, Kit.Size(d.TotalSize), Kit.Size(d.TotalSize - d.TotalFreeSpace), Kit.Size(d.AvailableFreeSpace), ((d.TotalSize - d.TotalFreeSpace) * 100 / Math.Max(1, d.TotalSize)) + "%" }));
            return 0;
        }

        static int JunkCmd(List<string> a, CancellationToken ct)
        {
            bool clean = Cli.Flag(a, "--clean"), all = Cli.Flag(a, "--all"), box = Cli.Flag(a, "--box");
            string only = Cli.Opt(a, "--only");
            var cats = Junk.All();
            if (only != null) { var ids = new HashSet<string>(only.Split(',').Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase); cats = cats.Where(c => ids.Contains(c.Id)).ToList(); }
            else if (!all) cats = cats.Where(c => c.Default).ToList();
            foreach (var c in cats) { Cli.Progress(I18n.T(c.Name)); Junk.Scan(c, ct); }
            Cli.ProgressEnd();
            if (!clean)
            {
                if (Cli.Json) { Cli.JsonOut(cats.Select(c => new Dictionary<string, object> { ["id"] = c.Id, ["name"] = I18n.T(c.Name), ["size"] = c.Size, ["files"] = c.Count, ["note"] = c.Note == null ? null : I18n.T(c.Note) }).ToList()); return 0; }
                Cli.Table(new[] { "id", I18n.T("항목"), I18n.T("크기"), I18n.T("파일"), "" }, cats.Select(c => (IList<string>)new[] { c.Id, I18n.T(c.Name), Kit.Size(c.Size), c.Count.ToString("N0"), c.Note == null ? "" : I18n.T(c.Note) }));
                Cli.Out(I18n.F("합계 {0} · 정리하려면 --clean", Kit.Size(cats.Sum(c => c.Size))));
                return 0;
            }
            if (box) foreach (var c in cats.Where(c => !Junk.Boxable(c))) Cli.Err(I18n.F("{0}: 되돌림 상자에 담을 수 없어 건너뜀", I18n.T(c.Name)));
            if (box) cats = cats.Where(Junk.Boxable).ToList();
            if (!Cli.Confirm(I18n.F(box ? "{0} 를 되돌림 상자에 담을까요?" : "{0} 를 정리할까요?", Kit.Size(cats.Sum(c => c.Size))))) return 1;
            long freed = 0; int skipped = 0;
            foreach (var c in cats.Where(c => c.Size > 0 || c.Count > 0))
            {
                if (c.NeedsAdmin && !Kit.IsAdmin) { Cli.Err(I18n.F("{0}: 관리자 권한이 없어 건너뜀", I18n.T(c.Name))); continue; }
                Cli.Progress(I18n.T(c.Name));
                var r = Junk.Clean(c, ct, null, box); freed += r.freed; skipped += r.skipped;
            }
            Cli.ProgressEnd();
            if (box) { if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["freed"] = 0, ["boxed"] = freed, ["skipped"] = skipped }); else Cli.Out(I18n.F("{0} 를 되돌림 상자에 담음 · 건너뜀 {1}개", Kit.Size(freed), skipped)); return 0; }
            if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["freed"] = freed, ["skipped"] = skipped });
            else Cli.Out(I18n.F("{0} 확보 · 건너뜀 {1}개", Kit.Size(freed), skipped));
            return 0;
        }

        static int FilesCmd(List<string> a, bool unused, CancellationToken ct)
        {
            long min = ParseSize(Cli.Opt(a, "--min"), unused ? 10L << 20 : 100L << 20);
            int top = int.TryParse(Cli.Opt(a, "--top"), out var tp) ? tp : 50;
            int days = int.TryParse(Cli.Opt(a, "--days"), out var dd) ? dd : 365;
            bool acc = Cli.Flag(a, "--access");
            var roots = Roots(a);
            int seen = 0;
            Action<string> prog = d => { if ((Interlocked.Increment(ref seen) & 255) == 0) Cli.Progress(d); };
            var res = unused ? Finder.Unused(roots, days, min, ct, prog, acc).Take(top).ToList() : Finder.Large(roots, min, top, ct, prog);
            Cli.ProgressEnd();
            if (Cli.Json) { Cli.JsonOut(res.Select(e => new Dictionary<string, object> { ["path"] = e.Path, ["size"] = e.Size, ["modified"] = e.Write.ToString("o"), ["accessed"] = e.Access.ToString("o") }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("크기"), I18n.T("수정한 날"), I18n.T("경로") },
                res.Select(e => (IList<string>)new[] { Kit.Size(e.Size), (unused && acc && e.Access > e.Write ? e.Access : e.Write).ToString("yyyy-MM-dd"), e.Path }));
            Cli.Out(I18n.F("{0}개 · {1}", res.Count, Kit.Size(res.Sum(e => e.Size))));
            return 0;
        }

        /// <summary>빈 폴더 찾기 · --delete 면 휴지통으로</summary>
        static int EmptyCmd(List<string> a, CancellationToken ct)
        {
            bool del = Cli.Flag(a, "--delete"), box = Cli.Flag(a, "--box"); if (box) del = true;
            var roots = Roots(a);
            int seen = 0;
            var res = Finder.EmptyDirs(roots, ct, d => { if ((Interlocked.Increment(ref seen) & 255) == 0) Cli.Progress(d); });
            Cli.ProgressEnd();
            if (Cli.Json && !del) { Cli.JsonOut(res.Select(e => (object)new Dictionary<string, object> { ["path"] = e.path, ["subdirs"] = e.subdirs }).ToList()); return 0; }
            foreach (var e in res) Cli.Out(e.path + (e.subdirs > 0 ? "  (+" + e.subdirs + ")" : ""));
            Cli.Out(I18n.F("빈 폴더 {0}개", res.Count));
            if (!del || res.Count == 0) return 0;
            if (!Cli.Confirm(I18n.F(box ? "빈 폴더 {0}개를 되돌림 상자에 담을까요?" : "빈 폴더 {0}개를 휴지통으로 보낼까요?", res.Count))) return 1;
            if (box) UndoBox.Put(res.Select(e => e.path), I18n.T("빈 폴더"), UndoBox.Days, ct); else Finder.Recycle(res.Select(e => e.path));
            int n = res.Count(e => !Directory.Exists(e.path));
            Cli.Out(I18n.F("빈 폴더 {0}개 지움", n));
            return n == res.Count ? 0 : 1;
        }

        static int ExcludeCmd(List<string> a)
        {
            if (a.Count >= 2 && (a[0] == "add" || a[0] == "remove"))
            {
                string d = Path.GetFullPath(a[1]).TrimEnd('\\');
                if (a[0] == "add") Finder.SetExclusions(Finder.Exclusions.Concat(new[] { d }));
                else Finder.SetExclusions(Finder.Exclusions.Where(x => !x.Equals(d, StringComparison.OrdinalIgnoreCase)));
            }
            else if (a.Count > 0) { Cli.Err(I18n.T("사용법: spaceup exclude [add|remove DIR]")); return 2; }
            if (Cli.Json) { Cli.JsonOut(Finder.Exclusions.Cast<object>().ToList()); return 0; }
            foreach (var x in Finder.Exclusions) Cli.Out(x);
            Cli.Out(I18n.F("제외할 폴더 {0}개", Finder.Exclusions.Length));
            return 0;
        }

        // 🧪 실험실 시스템 튜닝: 상태 보기 · 모두 되돌리기
        static int LabsCmd(List<string> a)
        {
            if (a.Count > 0 && a[0].Equals("revert", StringComparison.OrdinalIgnoreCase))
            {
                var fail = Labs.RevertAll(out bool needAdmin);
                foreach (var f in fail) Cli.Err(f);
                if (needAdmin) { Cli.Err(I18n.T("HKLM 값은 관리자 권한이 필요합니다. 관리자 터미널에서 다시 실행하세요.")); return 1; }
                if (fail.Count > 0) return 1;
                Cli.Out(I18n.T("바꾼 Windows 값을 모두 원래대로 되돌렸습니다. 일부는 다시 시작해야 적용됩니다."));
                return 0;
            }
            if (a.Count > 0) { Cli.Err(I18n.T("사용법: spaceup labs [revert]")); return 2; }
            if (Cli.Json)
            {
                Cli.JsonOut(Labs.SysLabs.Select(x => (object)new Dictionary<string, object> { ["id"] = x.Id, ["on"] = Labs.On(x.Id), ["backup"] = Labs.HasBackup(x), ["now"] = Labs.Now(x) }).ToList());
                return 0;
            }
            Cli.Table(new[] { "id", I18n.T("이름"), I18n.T("켜짐"), I18n.T("백업"), I18n.T("지금 값") },
                Labs.SysLabs.Select(x => (IList<string>)new[] { x.Id, I18n.T(x.Name), Labs.On(x.Id) ? "O" : "-", Labs.HasBackup(x) ? "O" : "-", Labs.Now(x) }));
            return 0;
        }

        /// <summary>제거할 때 (setup.ini cleanup.exec) · 창 없이: 바꾼 시스템 값을 되돌림. HKLM 백업이 있는데 관리자가 아니면 관리자로 다시 실행해 기다림</summary>
        static int LabsRevertQuiet()
        {
            try
            {
                Labs.RevertAll(out bool needAdmin);
                if (needAdmin) Kit.RelaunchElevated("--labs-revert", true);
                return Labs.AnyBackup ? 1 : 0;
            }
            catch (Exception ex) { Kit.Log("--labs-revert: " + ex.Message); return 1; }
        }

        static bool LabOff(string id, string name)
        {
            if (Labs.On(id)) return false;
            Cli.Err(I18n.F("실험 기능입니다. 앱의 설정 › 실험실에서 '{0}' 을(를) 먼저 켜세요.", I18n.T(name)));
            return true;
        }

        static int SimilarCmd(List<string> a, CancellationToken ct)
        {
            int dist = int.TryParse(Cli.Opt(a, "--dist"), out var dd) ? dd : 6;
            var res = Photos.Find(Roots(a), dist, ct, (p, m) => Cli.Progress((p >= 0 ? (int)(p * 100) + "%  " : "") + I18n.T(m ?? "")));
            Cli.ProgressEnd();
            if (Cli.Json) { Cli.JsonOut(res.Select(g => new Dictionary<string, object> { ["files"] = g.Photos.Select(f => f.File.Path).ToList(), ["samePicture"] = g.SamePicture, ["suggested"] = g.Best?.File.Path, ["reason"] = I18n.T(g.Reason) }).ToList()); return 0; }
            foreach (var g in res)
            {
                Cli.Out(I18n.F("── 닮은 사진 {0}장", g.Photos.Count) + " · " + I18n.T(g.Reason));
                foreach (var f in g.Photos) Cli.Out((f == g.Best ? " * " : "   ") + Kit.Size(f.File.Size).PadLeft(10) + "  " + (f.W + "x" + f.H).PadRight(11) + "  " + f.File.Path);
            }
            Cli.Out(I18n.F("닮은 사진 묶음 {0}개 (* 추천)", res.Count) + (Photos.Unread > 0 ? " · " + I18n.F("읽지 못한 사진 {0}장", Photos.Unread) : ""));
            return 0;
        }

        static int UndoCmd(List<string> a, CancellationToken ct)
        {
            string to = Cli.Opt(a, "--to"); var all = UndoBox.All(); string act = a.Count > 0 ? a[0].ToLowerInvariant() : "list";
            if (act == "list")
            {
                if (Cli.Json) { Cli.JsonOut(all.Select(b => new Dictionary<string, object> { ["id"] = b.Id, ["drive"] = b.Drive, ["at"] = b.At.ToString("o"), ["until"] = b.Until.ToString("o"), ["expired"] = b.Expired, ["why"] = b.Why, ["files"] = b.Count, ["size"] = b.Size }).ToList()); return 0; }
                Cli.Table(new[] { "ID", I18n.T("크기"), I18n.T("파일"), I18n.T("보관 기한"), I18n.T("무엇") }, all.Select(b => (IList<string>)new[] { b.Id, Kit.Size(b.Size), b.Count.ToString("N0"), b.Until.ToString("yyyy-MM-dd") + (b.Expired ? " " + I18n.T("(지남)") : ""), b.Why + "  " + b.Drive }));
                Cli.Out(I18n.F("상자가 차지한 공간 {0} · 묶음 {1}개", Kit.Size(all.Sum(b => b.Size)), all.Count)); return 0;
            }
            if (act != "restore" && act != "purge" && act != "keep" || a.Count < 2) { Cli.Err(I18n.T("사용법: spaceup undo [restore|purge|keep ID] [--to DIR]")); return 2; }
            var pick = all.Where(b => b.Id.Equals(a[1], StringComparison.OrdinalIgnoreCase)).ToList(); if (pick.Count == 0) { Cli.Err(I18n.F("그런 묶음이 없습니다: {0}", a[1])); return 2; }
            if (act == "keep") { foreach (var b in pick) { UndoBox.Extend(b, UndoBox.Days); Cli.Out(b.Id + " → " + b.Until.ToString("yyyy-MM-dd")); } return 0; }
            if (act == "purge")
            {
                if (!Cli.Confirm(I18n.F("파일 {0}개 · {1} 를 상자에서 완전히 지웁니다. 되돌릴 수 없습니다.", pick.Sum(b => b.Count).ToString("N0"), Kit.Size(pick.Sum(b => b.Size))))) return 1;
                long freed = pick.Sum(b => UndoBox.Purge(b)); if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["freed"] = freed }); else Cli.Out(I18n.F("{0} 확보", Kit.Size(freed))); return 0;
            }
            int done = 0, renamed = 0, fail = 0;
            foreach (var b in pick) { var r = UndoBox.Restore(b, null, to == null ? null : Path.GetFullPath(to), ct); done += r.Done; renamed += r.Renamed; fail += r.FailCount; if (r.FailCount > 0) Cli.Err(r.WhyText); }
            if (Cli.Json) Cli.JsonOut(new Dictionary<string, object> { ["restored"] = done, ["renamed"] = renamed, ["failed"] = fail }); else Cli.Out(I18n.F("{0}개를 되돌렸습니다.", done) + (renamed > 0 ? " " + I18n.F("같은 이름이 이미 있던 {0}개는 이름 뒤에 (되돌림) 을 붙였습니다.", renamed) : ""));
            return fail == 0 ? 0 : 1;
        }

        static int GrowCmd(List<string> a, CancellationToken ct)
        {
            bool rec = Cli.Flag(a, "--record"); string dir = Path.GetFullPath(a.Count > 0 ? a[0] : Quiet.DailyRoot); if (dir.Length > 3) dir = dir.TrimEnd('\\');
            if (!Directory.Exists(dir)) { Cli.Err(I18n.F("폴더가 없습니다: {0}", dir)); return 2; }
            if (rec) { Cli.Progress(dir); Quiet.Record(dir, ct); Cli.ProgressEnd(); }
            var w = Growth.Week(dir);
            if (w == null) { if (Cli.Json) Cli.JsonOut(null); else Cli.Out("비교할 기록이 모자랍니다. --record 로 기록해 두고 하루 넘게 지난 뒤 다시 하세요."); return 0; }
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["root"] = w.Root, ["from"] = w.Old.ToString("o"), ["to"] = w.New.ToString("o"), ["change"] = w.Now - w.Was, ["other"] = w.Rest, ["folders"] = w.Rows.Select(r => new Dictionary<string, object> { ["path"] = r.Path, ["change"] = r.Delta, ["before"] = r.Was, ["now"] = r.Now, ["new"] = r.New, ["gone"] = r.Gone, ["movedFrom"] = r.From }).ToList() }); return 0; }
            Cli.Table(new[] { I18n.T("변화"), I18n.T("예전"), I18n.T("지금"), I18n.T("폴더") }, w.Rows.Take(40).Select(r => (IList<string>)new[] { Growth.Signed(r.Delta), Kit.Size(r.Was), Kit.Size(r.Now), r.Path + (r.From != null ? "  ← " + r.From : "") }));
            Cli.Out(I18n.F("{0} · {1} → {2} ({3}) · 전체 {4}", w.Root, w.Old.ToString("MM-dd HH:mm"), w.New.ToString("MM-dd HH:mm"), Growth.Span(w.Days), Growth.Signed(w.Now - w.Was))); return 0;
        }

        static int GuardCmd(List<string> a, CancellationToken ct)
        {
            string lim = Cli.Opt(a, "--limit"), why = Cli.Opt(a, "--why"), act = a.Count > 0 ? a[0].ToLowerInvariant() : "list";
            if (act == "add" && a.Count > 1)
            {
                long l = ParseSize(lim, 0); if (l < 1 << 20 || !Directory.Exists(a[1])) { Cli.Err(I18n.T(l < 1 << 20 ? "한도를 1M 보다 크게 적어 주세요 (예: --limit 20G)" : "폴더가 없습니다")); return 2; }
                Guards.Measure(Guards.Set(a[1], l, why), ct, false); Guards.Save();
            }
            else if (act == "remove" && a.Count > 1) { if (!Guards.Remove(Path.GetFullPath(a[1]))) { Cli.Err(I18n.T("지켜보던 폴더가 아닙니다")); return 2; } }
            else if (act == "check") { foreach (var g in Guards.All) { Cli.Progress(g.Path); Guards.Measure(g, ct, false); } Cli.ProgressEnd(); Guards.Save(); }
            else if (act != "list") { Cli.Err(I18n.T("사용법: spaceup guard [add DIR --limit 20G --why \"...\" | remove DIR | check]")); return 2; }
            if (Cli.Json) Cli.JsonOut(Guards.All.Select(g => new Dictionary<string, object> { ["path"] = g.Path, ["limit"] = g.Limit, ["size"] = g.Size, ["over"] = g.Over, ["why"] = g.Why, ["measured"] = g.At.ToString("o"), ["missing"] = g.Missing }).ToList());
            else Cli.Table(new[] { I18n.T("크기"), I18n.T("한도"), "", I18n.T("폴더"), I18n.T("까닭") }, Guards.All.Select(g => (IList<string>)new[] { g.Size < 0 ? "—" : Kit.Size(g.Size), Kit.Size(g.Limit), I18n.T(g.Missing ? "없음" : g.Over ? "넘음" : ""), g.Path, g.Why }));
            return act == "check" && Guards.All.Any(g => g.Over) ? 3 : 0;
        }

        static int CompressCmd(List<string> a, CancellationToken ct)
        {
            if (LabOff("compress", "폴더 NTFS 압축")) return 3;
            bool lzx = Cli.Flag(a, "--lzx"), undo = Cli.Flag(a, "--undo");
            if (a.Count == 0) { Cli.Err(I18n.T("사용법: spaceup compress <DIR> [--lzx] [--undo]")); return 2; }
            string dir = Path.GetFullPath(a[0]);
            var why = Labs.CompressBlocked(dir);
            if (why != null) { Cli.Err(I18n.T(why)); return 2; }
            if (!Cli.Confirm(I18n.F(undo ? "{0} 의 압축을 풀까요?" : "{0} 를 압축할까요?", dir))) return 1;
            Cli.Progress("compact.exe…");
            var r = Labs.Compress(dir, lzx, undo, ct);
            Cli.ProgressEnd();
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["before"] = r.before, ["after"] = r.after, ["code"] = r.code }); return r.code == 0 ? 0 : 1; }
            Cli.Out(I18n.F("디스크에서 차지하는 크기: {0} → {1}", Kit.Size(r.before), Kit.Size(r.after)));
            return r.code == 0 ? 0 : 1;
        }

        static int DupesCmd(List<string> a, CancellationToken ct)
        {
            long min = ParseSize(Cli.Opt(a, "--min"), 1L << 20);
            var res = Finder.Dupes(Roots(a), min, ct, (p, m) => Cli.Progress((p >= 0 ? (int)(p * 100) + "%  " : "") + I18n.T(m ?? "")));
            Cli.ProgressEnd();
            if (Cli.Json) { Cli.JsonOut(res.Select(g => new Dictionary<string, object> { ["size"] = g.Size, ["hash"] = g.Hash, ["files"] = g.Files.Select(f => f.Path).ToList() }).ToList()); return 0; }
            foreach (var g in res)
            {
                Cli.Out(I18n.F("── 같은 파일 {0}개 · 낭비 {1}", g.Files.Count, Kit.Size(g.Waste)));
                foreach (var f in g.Files) Cli.Out("   " + f.Path);
            }
            Cli.Out(I18n.F("중복 묶음 {0}개 · 낭비 {1}", res.Count, Kit.Size(res.Sum(g => g.Waste))));
            return 0;
        }

        static int SizeCmd(List<string> a, CancellationToken ct)
        {
            int top = int.TryParse(Cli.Opt(a, "--top"), out var tp) ? tp : 20;
            string dir = a.Count > 0 ? a[0] : Environment.CurrentDirectory;
            if (!Directory.Exists(dir)) { Cli.Err(I18n.F("폴더가 없습니다: {0}", dir)); return 2; }
            var tr = DirTree.Build(dir, ct, (d, s) => Cli.Progress(Kit.Size(s) + "  " + d));
            Cli.ProgressEnd();
            var n = tr.Get(tr.Root);
            var kids = n.Kids.OrderByDescending(k => k.Size).Take(top).ToList();
            if (Cli.Json) { Cli.JsonOut(new Dictionary<string, object> { ["path"] = n.Path, ["size"] = n.Size, ["files"] = n.Files, ["ownFiles"] = n.Own, ["children"] = kids.Select(k => new Dictionary<string, object> { ["path"] = k.Path, ["size"] = k.Size, ["files"] = k.Files }).ToList() }); return 0; }
            var rows = kids.Select(k => (IList<string>)new[] { Kit.Size(k.Size), (k.Size * 100.0 / Math.Max(1, n.Size)).ToString("0.0") + "%", k.Files.ToString("N0"), Path.GetFileName(k.Path) }).ToList();
            if (n.OwnFiles > 0) rows.Add(new[] { Kit.Size(n.Own), (n.Own * 100.0 / Math.Max(1, n.Size)).ToString("0.0") + "%", n.OwnFiles.ToString("N0"), I18n.T("(이 폴더의 파일)") });
            Cli.Table(new[] { I18n.T("크기"), "%", I18n.T("파일"), I18n.T("이름") }, rows);
            Cli.Out(I18n.F("{0} · 파일 {1}개", Kit.Size(n.Size), n.Files.ToString("N0")) + "  " + n.Path);
            return 0;
        }

        static int TreeCmd(List<string> a, CancellationToken ct)
        {
            int depth = int.TryParse(Cli.Opt(a, "--depth"), out var dp) ? Math.Max(0, dp) : 2;
            long min = ParseSize(Cli.Opt(a, "--min"), 100L << 20);
            bool compare = Cli.Flag(a, "--compare"), types = Cli.Flag(a, "--types");
            int files = int.TryParse(Cli.Opt(a, "--files"), out var fl) ? fl : 0;
            string dir = a.Count > 0 ? a[0] : Environment.CurrentDirectory;
            if (!Directory.Exists(dir)) { Cli.Err(I18n.F("폴더가 없습니다: {0}", dir)); return 2; }
            // 비교할 스냅숏은 이번에 훑기 전에 고름 (훑으면 새 스냅숏이 생김)
            var prev = compare ? Snapshots.List(Path.GetFullPath(dir).Length > 3 ? Path.GetFullPath(dir).TrimEnd('\\') : Path.GetFullPath(dir)).FirstOrDefault() : null;
            var old = prev != null ? Snapshots.Load(prev) : null;
            var tr = DirTree.Build(dir, ct, (d, s) => Cli.Progress(Kit.Size(s) + "  " + d));
            Cli.ProgressEnd();
            var root = tr.RootNode;
            long? Delta(DirTree.Node n) => old == null ? (long?)null : old.TryGetValue(n.Path, out var o) ? n.Size - o.size : n.Size;
            var list = new List<(DirTree.Node n, int d)>();
            void Walk(DirTree.Node n, int d) { list.Add((n, d)); if (d >= depth) return; foreach (var k in n.Kids.Where(k => k.Size >= min).OrderByDescending(k => k.Size)) Walk(k, d + 1); }
            Walk(root, 0);
            if (Cli.Json)
            {
                Cli.JsonOut(new Dictionary<string, object>
                {
                    ["root"] = tr.Root, ["cluster"] = tr.Cluster, ["comparedWith"] = prev?.At.ToString("o"),
                    ["folders"] = list.Select(x => new Dictionary<string, object> { ["path"] = x.n.Path, ["depth"] = x.d, ["size"] = x.n.Size, ["allocated"] = x.n.Alloc, ["files"] = x.n.Files, ["folders"] = x.n.Dirs, ["lastChange"] = x.n.Latest == DateTime.MinValue ? null : x.n.Latest.ToString("o"), ["change"] = Delta(x.n) }).ToList(),
                    ["types"] = types ? tr.Exts.Take(30).Select(x => new Dictionary<string, object> { ["ext"] = x.Name, ["size"] = x.Size, ["allocated"] = x.Alloc, ["files"] = x.Count }).ToList() : null,
                    ["largest"] = files > 0 ? tr.Top.Take(files).Select(f => new Dictionary<string, object> { ["path"] = f.Path, ["size"] = f.Size }).ToList() : null
                });
                return 0;
            }
            string Sg(long? d) => d == null ? "" : d == 0 ? "0" : (d > 0 ? "+" : "-") + Kit.Size(Math.Abs(d.Value));
            Cli.Table(new[] { I18n.T("크기"), I18n.T("할당"), I18n.T("파일"), I18n.T("폴더"), "%", old != null ? I18n.T("변화") : "", I18n.T("이름") },
                list.Select(x => (IList<string>)new[] { Kit.Size(x.n.Size), Kit.Size(x.n.Alloc), x.n.Files.ToString("N0"), x.n.Dirs.ToString("N0"),
                    x.n.Parent == null ? "100%" : (x.n.Size * 100.0 / Math.Max(1, x.n.Parent.Size)).ToString("0.0") + "%", Sg(Delta(x.n)), new string(' ', x.d * 2) + (x.d == 0 ? x.n.Path : Path.GetFileName(x.n.Path)) }));
            if (types)
            {
                Cli.Out("");
                Cli.Table(new[] { I18n.T("파일 종류"), I18n.T("크기"), I18n.T("파일") }, tr.Exts.Take(20).Select(x => (IList<string>)new[] { x.Name.Length == 0 ? I18n.T("(확장자 없음)") : x.Name, Kit.Size(x.Size), x.Count.ToString("N0") }));
            }
            if (files > 0)
            {
                Cli.Out("");
                Cli.Table(new[] { I18n.T("크기"), I18n.T("파일") }, tr.Top.Take(files).Select(f => (IList<string>)new[] { Kit.Size(f.Size), f.Path }));
            }
            Cli.Out(I18n.F("{0} · 할당 {1} · 파일 {2}개 · 폴더 {3}개", Kit.Size(root.Size), Kit.Size(root.Alloc), root.Files.ToString("N0"), root.Dirs.ToString("N0"))
                + (prev != null ? "  · " + I18n.F("{0} 와 비교 ({1})", prev.At.ToString("MM-dd HH:mm"), Sg(Delta(root))) : compare ? "  · " + I18n.T("비교할 예전 스냅숏이 없습니다") : ""));
            return 0;
        }

        static int ProgramsCmd()
        {
            var ps = Finder.Programs().OrderByDescending(p => p.Size).ToList();
            if (Cli.Json) { Cli.JsonOut(ps.Select(p => new Dictionary<string, object> { ["name"] = p.Name, ["publisher"] = p.Publisher, ["version"] = p.Version, ["size"] = p.Size, ["lastUsed"] = p.LastUsed?.ToString("o"), ["installed"] = p.Installed?.ToString("o"), ["dir"] = p.Dir }).ToList()); return 0; }
            Cli.Table(new[] { I18n.T("크기"), I18n.T("마지막 사용"), I18n.T("이름"), I18n.T("버전") },
                ps.Select(p => (IList<string>)new[] { p.Size > 0 ? Kit.Size(p.Size) : "—", p.LastUsed?.ToString("yyyy-MM-dd") ?? "—", p.Name, p.Version ?? "" }));
            return 0;
        }
    }
}
