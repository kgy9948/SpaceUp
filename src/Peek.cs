// 미리 열기: 지우기 전에 파일 안을 그 자리에서 봄. 다른 프로그램을 띄우지 않고, 클라우드 파일은 내려받지 않으며, 아무것도 바꾸지 않는다.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace StoraNow
{
    public static class Peek
    {
        public sealed class View : IDisposable { public Bitmap Image; public string Text; public string Kind; public void Dispose() { Image?.Dispose(); } }
        static readonly string[] Zips = { ".zip", ".jar", ".apk", ".xapk", ".docx", ".xlsx", ".pptx", ".hwpx", ".epub", ".nupkg", ".cbz", ".vsix" };
        static readonly string[] Runs = { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".bat", ".cmd", ".com", ".scr", ".ps1", ".vbs", ".js", ".jse", ".wsf", ".hta", ".lnk", ".url", ".reg", ".cpl", ".msc", ".jar", ".pif", ".inf", ".application", ".appref-ms" };
        /// <summary>눌러서 열면 실행되는 파일 (열지 않고 위치만 보여 줌)</summary>
        public static bool Runnable(string p) => Runs.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase);

        /// <summary>파일 안 들여다보기. real = 실제로 읽을 자리 (되돌림 상자 안이면 이름이 번호라서 따로 줌)</summary>
        public static View Look(string name, string real, int max)
        {
            var v = new View { Kind = "" };
            try
            {
                if (!Safe.TryStat(real, out var s)) { v.Text = I18n.T("파일이 없습니다 (옮겼거나 이미 지운 파일)."); return v; }
                if (s.IsDir) { v.Text = I18n.T("빈 폴더입니다."); return v; }
                if (Safe.IsCloud(s.Attr)) { v.Text = I18n.T("클라우드에만 있는 파일이라 열지 않았습니다 (열면 내려받습니다)."); return v; }
                if (s.Size == 0) { v.Text = I18n.T("빈 파일입니다 (0바이트)."); return v; }
                string ext = Path.GetExtension(name).ToLowerInvariant();
                if (Photos.IsImage(name) || ext == ".ico")
                {
                    if (s.Size > 200L << 20) { v.Text = I18n.T("너무 큰 그림이라 미리 보지 않습니다."); return v; }
                    v.Image = Load(real, max, out int w, out int h); v.Kind = w + " × " + h; return v;
                }
                if (Zips.Contains(ext) && s.Size < 4L << 30)
                {
                    using (var fs = OpenRead(real)) using (var z = new ZipArchive(fs, ZipArchiveMode.Read))
                    {
                        var b = new StringBuilder(); int n = 0; long sum = 0;
                        foreach (var e in z.Entries) { sum += e.Length; if (++n <= 300 && e.FullName.Length > 0) b.AppendLine((e.FullName.EndsWith("/") ? "" : Kit.Size(e.Length)).PadLeft(9) + "   " + Clean(e.FullName)); }
                        v.Kind = I18n.F("안에 {0}개 · 풀면 {1}", z.Entries.Count, Kit.Size(sum)); v.Text = b.ToString() + (n > 300 ? "…" : ""); return v;
                    }
                }
                if (ext == ".exe" || ext == ".dll" || ext == ".msi")
                {
                    var i = FileVersionInfo.GetVersionInfo(real.Length < 248 ? real : Safe.Long(real)); var b = new StringBuilder();
                    void L(string k, string x) { if (!string.IsNullOrWhiteSpace(x)) b.AppendLine(I18n.T(k) + ": " + Clean(x.Trim())); }
                    L("이름", i.ProductName ?? i.FileDescription); L("설명", i.FileDescription); L("버전", i.ProductVersion); L("만든 곳", i.CompanyName);
                    v.Kind = I18n.T("프로그램 · 설치 파일"); v.Text = b.Length > 0 ? b.ToString() : I18n.T("프로그램 정보가 들어 있지 않습니다."); return v;
                }
                using (var fs = OpenRead(real))
                {
                    var buf = new byte[(int)Math.Min(64 << 10, s.Size)]; int n = 0, r; while (n < buf.Length && (r = fs.Read(buf, n, buf.Length - n)) > 0) n += r;
                    string t = Decode(buf, n, out string enc);
                    if (t != null) { v.Kind = enc; v.Text = t.Replace("\r\n", "\n").Replace("\n", "\r\n") + (s.Size > n ? "\r\n…" : ""); return v; }
                    v.Kind = What(buf, n);
                    v.Text = I18n.T("SpaceUp 안에서는 볼 수 없는 종류입니다."); return v;
                }
            }
            catch (UnauthorizedAccessException) { v.Text = I18n.T("권한이 없어 열지 못했습니다."); }
            catch (IOException) { v.Text = I18n.T("다른 프로그램이 쓰고 있어 열지 못했습니다."); }
            catch (Exception ex) { v.Image?.Dispose(); v.Image = null; v.Text = I18n.T("깨졌거나 읽을 수 없는 파일입니다.") + "\r\n" + ex.GetType().Name; }
            return v;
        }
        static FileStream OpenRead(string p) => new FileStream(Safe.Long(p), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        static string Clean(string s) => new string(s.Select(c => char.IsControl(c) || c >= '\u202A' && c <= '\u202E' || c >= '\u2066' && c <= '\u2069' ? '·' : c).ToArray());

        /// <summary>그림을 긴 변 max 이하로 (EXIF 방향 반영). w, h = 원래 크기</summary>
        public static Bitmap Load(string path, int max, out int w, out int h, RectangleF? crop = null)
        {
            using (var fs = OpenRead(path)) using (var img = Image.FromStream(fs, false, false))
            {
                Photos.Orient(img); w = img.Width; h = img.Height;
                var src = crop == null ? new RectangleF(0, 0, w, h) : new RectangleF(crop.Value.X * w, crop.Value.Y * h, Math.Min(w, crop.Value.Width), Math.Min(h, crop.Value.Height));
                if (crop != null) { src.X = Math.Max(0, Math.Min(w - src.Width, src.X - src.Width / 2)); src.Y = Math.Max(0, Math.Min(h - src.Height, src.Y - src.Height / 2)); }
                double k = Math.Min(1, max / Math.Max(src.Width, src.Height));
                var b = new Bitmap(Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k)));
                using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(img, new RectangleF(0, 0, b.Width, b.Height), src, GraphicsUnit.Pixel); }
                return b;
            }
        }

        /// <summary>글 파일이면 글자로 (UTF-8 · UTF-16 · 한국어 949). 글이 아니면 null</summary>
        internal static string Decode(byte[] b, int n, out string enc)
        {
            enc = "";
            if (n >= 2 && b[0] == 0xFF && b[1] == 0xFE) { enc = "UTF-16"; return Encoding.Unicode.GetString(b, 2, (n - 2) & ~1); }
            if (n >= 2 && b[0] == 0xFE && b[1] == 0xFF) { enc = "UTF-16 BE"; return Encoding.BigEndianUnicode.GetString(b, 2, (n - 2) & ~1); }
            int bad = 0; for (int i = 0; i < n; i++) if (b[i] == 0) return null; else if (b[i] < 32 && b[i] != 9 && b[i] != 10 && b[i] != 13 && b[i] != 12 && b[i] != 27) bad++;
            if (bad > n / 100) return null;
            int off = n >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
            for (int cut = 0; cut < 4 && n - cut > off; cut++) try { enc = "UTF-8"; return new UTF8Encoding(false, true).GetString(b, off, n - cut - off); } catch (DecoderFallbackException) { }   // 끝에서 잘린 글자
            for (int cut = 0; cut < 2; cut++) try { enc = "CP949"; return Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b, 0, n - cut); } catch (DecoderFallbackException) { }
            return null;
        }
        static string What(byte[] b, int n)
        {
            string a = Encoding.ASCII.GetString(b, 0, Math.Min(n, 16));
            if (a.StartsWith("%PDF")) return "PDF"; if (n > 12 && a.Substring(4, 4) == "ftyp") return I18n.T("동영상 (MP4 · MOV)"); if (b[0] == 0x1A && b[1] == 0x45) return I18n.T("동영상 (MKV · WebM)");
            if (a.StartsWith("7z")) return "7z"; if (a.StartsWith("Rar!")) return "RAR"; if (a.StartsWith("ID3") || b[0] == 0xFF && (b[1] & 0xE0) == 0xE0) return I18n.T("소리 (MP3)"); if (a.StartsWith("RIFF")) return "WAV · AVI"; if (a.StartsWith("fLaC")) return "FLAC";
            return "";
        }
    }

    /// <summary>파일 이름 · 경로 · 사용자가 적은 글 한 줄. 화면 언어가 영어여도 옮기지 않고 그대로 (Text 가 아니라 Value 에 둠)</summary>
    public sealed class RawLine : Control
    {
        string _v = ""; readonly int _max; readonly Color _fore;
        /// <summary>max: 자동 폭의 끝 (0 = 폭을 스스로 정하지 않음)</summary>
        public RawLine(string value, Font font, Color fore, int max = 0) { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true); SetStyle(ControlStyles.Selectable, false); BackColor = Color.Transparent; Font = font; _fore = fore; _max = max; TabStop = false; AccessibleRole = AccessibleRole.StaticText; Value = value; }
        public string Value
        {
            get => _v;
            set { _v = value ?? ""; AccessibleName = _v; if (_max > 0) { var sz = TextRenderer.MeasureText(_v.Length == 0 ? " " : _v, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine); Size = new Size(Math.Min(_max, sz.Width + 2), sz.Height + 2); } Invalidate(); }
        }
        protected override void OnPaint(PaintEventArgs e) => TextRenderer.DrawText(e.Graphics, _v, Font, ClientRectangle, _fore, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | (_v.IndexOf('\\') >= 0 ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis));
    }

    /// <summary>미리 열기 창: 지울 목록을 하나씩 넘겨 보며, 남길 것은 빼 둘 수 있음</summary>
    public sealed class PeekForm : ThemedForm
    {
        public sealed class Entry { public string Name, Real, Info; public bool Keep; public object Tag; }
        readonly List<Entry> _l; int _i; readonly bool _pick;
        readonly RawLine _name, _info; readonly Label _none; readonly PictureBox _pic; readonly TextBox _text; readonly TCheck _keep; readonly TButton _open, _prev, _next; Peek.View _view; int _seq;

        /// <summary>pick: '지울 것에서 빼기' 를 보임</summary>
        public PeekForm(List<Entry> list, int start, bool pick)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur; _l = list; _pick = pick; Text = I18n.T("미리 열기"); ShowInTaskbar = false; ShowMinMax = false; StartPosition = FormStartPosition.CenterParent; KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea; ClientSize = new Size(Math.Min(T.Dpi(820), wa.Width - 60), Math.Min(T.Dpi(600), wa.Height - 60)); MinimumSize = new Size(T.Dpi(520), T.Dpi(380));
            var root = new Panel { Dock = DockStyle.Fill, BackColor = t.Window, Padding = new Padding(T.Dpi(20), T.Dpi(12), T.Dpi(20), T.Dpi(14)) };
            _name = new RawLine("", t.Bold, t.Text) { Dock = DockStyle.Top, Height = T.Fh(28), BackColor = t.Window };
            _info = new RawLine("", t.Font, t.SubText) { Dock = DockStyle.Top, Height = T.Fh(26), BackColor = t.Window };
            var box = new Panel { Dock = DockStyle.Fill, BackColor = t.Border, Padding = new Padding(1) };
            _pic = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = t.Surface2, Visible = false };
            _text = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, BorderStyle = BorderStyle.None, BackColor = t.Surface, ForeColor = t.Text, Font = new Font("Consolas", 9.5f * T.UiScale), Visible = false, TabStop = false };
            _none = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = t.SubText, BackColor = t.Surface, UseMnemonic = false };
            box.Controls.Add(_pic); box.Controls.Add(_text); box.Controls.Add(_none); T.DarkScroll(_text);
            var bar = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, BackColor = t.Window, Padding = new Padding(0, T.Dpi(12), 0, 0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _keep = new TCheck("지우지 않고 남기기") { Visible = pick }; _keep.CheckedChanged += (s, e) => _l[_i].Keep = _keep.Checked;
            _prev = new TButton("이전", BtnKind.Normal); _next = new TButton("다음", BtnKind.Normal); _open = new TButton("열기", BtnKind.Normal); var close = new TButton(pick ? "다 봤습니다" : "닫기", BtnKind.Primary);
            _prev.Click += (s, e) => Go(-1); _next.Click += (s, e) => Go(1); close.Click += (s, e) => Close();
            _open.Click += (s, e) => { var x = _l[_i]; if (Peek.Runnable(x.Name) || x.Real != x.Name) Kit.Reveal(x.Real); else Kit.Open(x.Real); };
            bar.Controls.Add(L.Row(_keep), 0, 0); bar.Controls.Add(L.Row(_prev, _next, _open, close), 1, 0);
            root.Controls.Add(box); root.Controls.Add(_info); root.Controls.Add(_name); root.Controls.Add(bar); Controls.Add(root);
            _i = Math.Max(0, Math.Min(list.Count - 1, start));
            Shown += (s, e) => ShowOne();
            FormClosed += (s, e) => { _seq++; _pic.Image = null; _view?.Dispose(); };
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.Left || k == Keys.PageUp) { Go(-1); return true; }
            if (k == Keys.Right || k == Keys.PageDown) { Go(1); return true; }
            if (k == Keys.K && _pick) { _keep.Checked = !_keep.Checked; return true; }
            return base.ProcessCmdKey(ref m, k);
        }
        void Go(int d) { int n = _i + d; if (n < 0 || n >= _l.Count) return; _i = n; ShowOne(); }
        async void ShowOne()
        {
            var e = _l[_i]; int seq = ++_seq;
            _name.Value = Path.GetFileName(e.Name); _keep.Checked = e.Keep; _prev.Enabled = _i > 0; _next.Enabled = _i < _l.Count - 1;
            _open.Text = I18n.T(Peek.Runnable(e.Name) || e.Real != e.Name ? "위치 열기" : "열기");
            _info.Value = (_i + 1) + " / " + _l.Count + "   ·   " + e.Info + "   ·   " + Path.GetDirectoryName(e.Name);
            _none.Text = I18n.T("여는 중…");
            int max = Math.Max(640, Math.Max(ClientSize.Width, ClientSize.Height));
            var v = await Task.Run(() => Peek.Look(e.Name, e.Real, max));
            if (seq != _seq || IsDisposed) { v.Dispose(); return; }
            var old = _view; _view = v;
            _pic.Image = v.Image; _pic.Visible = v.Image != null;
            bool page = v.Image == null && v.Kind.Length > 0 && (v.Text ?? "").IndexOf('\n') >= 0;
            _text.Text = page ? v.Text : ""; _text.Visible = page; _none.Visible = v.Image == null && !page; _none.Text = (v.Kind.Length > 0 && !page ? v.Kind + "\n\n" : "") + v.Text;
            if (v.Kind.Length > 0) _info.Value = (_i + 1) + " / " + _l.Count + "   ·   " + v.Kind + "   ·   " + e.Info + "   ·   " + Path.GetDirectoryName(e.Name);
            _text.Select(0, 0); old?.Dispose();
        }
    }
}
