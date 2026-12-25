// 닮은 사진 고르기 창: 묶음마다 나란히 보고 지울 것을 직접 고름. 추천은 배지로만 보여 주고, 처음에는 모두 '남김'.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace StoraNow
{
    /// <summary>사진 한 칸: 그림 · 이름 · 크기, 누르면 남김 ↔ 지움</summary>
    sealed class PhotoTile : Control
    {
        public readonly Photo P; public bool Best, Out; public Bitmap Img; public event Action Toggled, Open;
        public PhotoTile(Photo p, int size) { P = p; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true); Size = new Size(size, size * 3 / 4 + T.Fh(64)); Margin = new Padding(0, 0, T.Dpi(12), T.Dpi(12)); Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.CheckButton; AccessibleName = Path.GetFileName(p.File.Path); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left) Toggled?.Invoke(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Right) Open?.Invoke(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) { Toggled?.Invoke(); e.Handled = true; } else if (e.KeyCode == Keys.Enter) { Open?.Invoke(); e.Handled = true; } }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g);
            using (var b = new SolidBrush(t.Window)) g.FillRectangle(b, ClientRectangle);
            var r = new RectangleF(1, 1, Width - 3, Height - 3); int ih = Width * 3 / 4; var edge = Out ? t.Danger : Best ? t.Accent : t.Border;
            using (var p = Theme.RoundRect(r, T.Dpi(8)))
            {
                using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p);
                var st = g.Save(); g.SetClip(p); var ir = new Rectangle(1, 1, Width - 3, ih);
                using (var b = new SolidBrush(t.Surface2)) g.FillRectangle(b, ir);
                if (Img != null)
                {
                    double k = Math.Min(ir.Width / (double)Img.Width, ir.Height / (double)Img.Height); int w = (int)(Img.Width * k), h = (int)(Img.Height * k);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(Img, ir.X + (ir.Width - w) / 2, ir.Y + (ir.Height - h) / 2, w, h);
                }
                if (Out) using (var b = new SolidBrush(Color.FromArgb(110, t.Window))) g.FillRectangle(b, ir);
                g.Restore(st);
                using (var pen = new Pen(edge, Out || Best || Focused ? T.Dpi(2) : 1)) g.DrawPath(pen, p);
                if (Focused) using (var p2 = Theme.RoundRect(RectangleF.Inflate(r, -T.Dpi(3), -T.Dpi(3)), T.Dpi(6))) using (var pen = new Pen(t.Text) { DashStyle = DashStyle.Dot }) g.DrawPath(pen, p2);
            }
            void Badge(string s, Color back, Color fore, bool right)
            {
                var sz = TextRenderer.MeasureText(s, t.Bold); var br = new RectangleF(right ? Width - sz.Width - T.Dpi(18) : T.Dpi(8), T.Dpi(8), sz.Width + T.Dpi(10), sz.Height + T.Dpi(4));
                using (var p = Theme.RoundRect(br, T.Dpi(6))) using (var b = new SolidBrush(back)) g.FillPath(b, p);
                TextRenderer.DrawText(g, s, t.Bold, Rectangle.Round(br), fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            if (Best) Badge(I18n.T("추천"), t.Accent, t.AccentText, false);
            Badge(I18n.T(Out ? "지움" : "남김"), Out ? t.Danger : t.Surface, Out ? t.OnDanger : t.Text, true);
            int x = T.Dpi(10), y = ih + T.Dpi(6), lw = Width - T.Dpi(20), lh = T.Fh(19); var fl = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, Path.GetFileName(P.File.Path), t.Bold, new Rectangle(x, y, lw, lh), t.Text, fl);
            TextRenderer.DrawText(g, P.W + "×" + P.H + " · " + Kit.Size(P.File.Size) + " · " + (P.Taken ?? P.File.Write).ToString("yyyy-MM-dd HH:mm:ss"), t.Small, new Rectangle(x, y + lh, lw, lh), t.SubText, fl);
            TextRenderer.DrawText(g, Path.GetDirectoryName(P.File.Path), t.Small, new Rectangle(x, y + lh * 2, lw, lh), t.SubText, fl | TextFormatFlags.PathEllipsis);
        }
        protected override void Dispose(bool d) { if (d) Img?.Dispose(); base.Dispose(d); }
    }

    public sealed class PhotoPickForm : ThemedForm
    {
        readonly List<PhotoGroup> _g; int _i; int _seq; bool _zoom; readonly HashSet<Photo> _out = new HashSet<Photo>();
        readonly Label _head, _why, _sum; readonly FlowLayoutPanel _tiles; readonly TButton _prev, _next, _take, _keepAll, _del; readonly TCheck _z;
        /// <summary>지우기로 한 사진들 (창을 닫은 뒤 부른 쪽이 지우는 방법을 묻고 처리)</summary>
        public List<FEntry> Chosen;

        public PhotoPickForm(List<PhotoGroup> groups)
        {
            T.DpiScale = T.FormScale(this);
            var t = T.Cur; _g = groups; Text = I18n.T("닮은 사진 고르기"); StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Kit.ExePath); } catch { }
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea; ClientSize = new Size(Math.Min(T.Dpi(1000), wa.Width - 60), Math.Min(T.Dpi(680), wa.Height - 60)); MinimumSize = new Size(T.Dpi(620), T.Dpi(460));
            var root = new Panel { Dock = DockStyle.Fill, BackColor = t.Window, Padding = new Padding(T.Dpi(20), T.Dpi(12), T.Dpi(20), T.Dpi(14)) };
            _head = new Label { Dock = DockStyle.Top, Height = T.Fh(28), Font = t.CardTitle, ForeColor = t.Text, BackColor = t.Window, AutoEllipsis = true };
            _why = new Label { Dock = DockStyle.Top, Height = T.Fh(28), ForeColor = t.SubText, BackColor = t.Window, AutoEllipsis = true };
            _tiles = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = t.Window, Padding = new Padding(0, T.Dpi(4), 0, 0) }; T.DarkScroll(_tiles);
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = t.Window, Padding = new Padding(0, T.Dpi(2), 0, T.Dpi(6)) };
            _prev = new TButton("이전 묶음"); _next = new TButton("다음 묶음"); _take = new TButton("추천만 남기기"); _keepAll = new TButton("모두 남기기"); _z = new TCheck("같은 자리 확대해서 비교");
            _z.Margin = new Padding(T.Dpi(6), T.Dpi(6), 0, 0);
            tools.Controls.AddRange(new Control[] { _prev, _next, _take, _keepAll, _z });
            var bar = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, BackColor = t.Window, Padding = new Padding(0, T.Dpi(10), 0, 0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _sum = new Label { AutoSize = false, Dock = DockStyle.Fill, Height = T.Ch(34), ForeColor = t.SubText, BackColor = t.Window, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            _del = new TButton("고른 사진 지우기…", BtnKind.Danger); var close = new TButton("닫기");
            bar.Controls.Add(_sum, 0, 0); bar.Controls.Add(L.Row(_del, close), 1, 0);
            root.Controls.Add(_tiles); root.Controls.Add(tools); root.Controls.Add(_why); root.Controls.Add(_head); root.Controls.Add(bar); Controls.Add(root);
            _prev.Click += (s, e) => Go(-1); _next.Click += (s, e) => Go(1); close.Click += (s, e) => Close();
            _take.Click += (s, e) => { var g = _g[_i]; foreach (var p in g.Photos) if (p == g.Best) _out.Remove(p); else _out.Add(p); Marks(); };
            _keepAll.Click += (s, e) => { foreach (var p in _g[_i].Photos) _out.Remove(p); Marks(); };
            _z.CheckedChanged += (s, e) => { _zoom = _z.Checked; Thumbs(); };
            _del.Click += (s, e) => { Chosen = _out.Select(p => p.File).ToList(); Close(); };
            Shown += (s, e) => Fill();
            FormClosed += (s, e) => _seq++;
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.PageDown) { Go(1); return true; }
            if (k == Keys.PageUp) { Go(-1); return true; }
            if (k == Keys.Z) { _z.Checked = !_z.Checked; return true; }
            return base.ProcessCmdKey(ref m, k);
        }
        internal void Go(int d) { int n = _i + d; if (n < 0 || n >= _g.Count) return; _i = n; Fill(); }
        internal bool TestTake() { if (!_take.Enabled) return false; var g = _g[_i]; foreach (var p in g.Photos) if (p != g.Best) _out.Add(p); Marks(); return true; }
        internal int OutCount => _out.Count;
        IEnumerable<PhotoTile> Tiles => _tiles.Controls.OfType<PhotoTile>();
        void Fill()
        {
            var g = _g[_i]; _tiles.SuspendLayout();
            foreach (var c in Tiles.ToList()) { _tiles.Controls.Remove(c); c.Dispose(); }
            int cols = g.Photos.Count == 2 ? 2 : 3, w = Math.Max(T.Dpi(200), (_tiles.ClientSize.Width - SystemInformation.VerticalScrollBarWidth) / cols - T.Dpi(12));
            w = Math.Min(w, (int)((_tiles.ClientSize.Height - T.Fh(64) - T.Dpi(20)) * 4 / 3.0)); w = Math.Max(T.Dpi(200), w);
            foreach (var p in g.Photos)
            {
                var c = new PhotoTile(p, w) { Best = p == g.Best };
                c.Toggled += () =>
                {
                    if (!_out.Remove(p)) { if (g.Photos.Count(x => !_out.Contains(x)) <= 1) { _why.Text = I18n.T("한 장은 남겨 둡니다. 모두 지우려면 탐색기에서 지우세요."); return; } _out.Add(p); }
                    Marks();
                };
                c.Open += () => { using (var f = new PeekForm(g.Photos.Select(x => new PeekForm.Entry { Name = x.File.Path, Real = x.File.Path, Info = Kit.Size(x.File.Size) }).ToList(), g.Photos.IndexOf(p), false)) f.ShowDialog(this); };
                _tiles.Controls.Add(c);
            }
            _tiles.ResumeLayout(true); _tiles.AutoScrollPosition = Point.Empty;
            _head.Text = I18n.F("{0} / {1}   {2}", _i + 1, _g.Count, I18n.F(g.SamePicture ? "크기 · 화질만 다른 같은 사진 {0}장" : "닮은 사진 {0}장", g.Photos.Count));
            _prev.Enabled = _i > 0; _next.Enabled = _i < _g.Count - 1; _take.Enabled = g.Best != null;
            Marks(); Thumbs(); Tiles.FirstOrDefault()?.Focus();
        }
        void Marks()
        {
            var g = _g[_i]; foreach (var c in Tiles) { bool o = _out.Contains(c.P); if (c.Out != o) { c.Out = o; c.Invalidate(); } }
            _why.Text = g.Best != null ? I18n.F("추천한 까닭: {0}. 고르는 것은 직접 하세요.", I18n.T(g.Reason)) : I18n.T("추천 없음: ") + I18n.T(g.Reason);
            _del.Enabled = _out.Count > 0;
            _sum.Text = _out.Count == 0 ? I18n.T("사진을 누르면 '지움' 으로 바뀝니다. 오른쪽 클릭 또는 Enter 로 크게 봅니다.") : I18n.F("지울 사진 {0}장 · {1}", _out.Count, Kit.Size(_out.Sum(p => p.File.Size)));
        }
        async void Thumbs()
        {
            int seq = ++_seq; var g = _g[_i]; var at = (g.Best ?? g.Photos.OrderByDescending(p => p.Sharp).First()).Focus; int big = g.Photos.Max(p => p.W);
            foreach (var c in Tiles.ToList())
            {
                var p = c.P; int w = c.Width; float frac = Math.Min(1f, w / (float)big);
                Bitmap b = null;
                try { b = await Task.Run(() => { try { return Safe.TryStat(p.File.Path, out var s) && !Safe.IsCloud(s.Attr) ? Peek.Load(p.File.Path, w, out _, out _, _zoom ? new RectangleF(at.X, at.Y, frac * p.W, frac * p.W * 3 / 4) : (RectangleF?)null) : null; } catch { return null; } }); } catch { }
                if (seq != _seq || IsDisposed || c.IsDisposed) { b?.Dispose(); return; }
                var old = c.Img; c.Img = b; old?.Dispose(); c.Invalidate();
            }
        }
    }
}
