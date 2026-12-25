// 🧪 빈 공간 지도 시간 여행: 저장해 둔 기록(스냅숏)을 넘기며, 디스크 전체를 네모로 나눠 무엇이 빈 공간을 밀어냈는지 봄.
// 한 번에 두 기록(지금 보는 것 · 바로 앞)만 메모리에 둔다.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;

namespace StoraNow
{
    /// <summary>네모 나누기 (주어진 차례를 지키는 squarify: 시간이 바뀌어도 자리가 크게 뛰지 않게)</summary>
    public static class Treemap
    {
        public static List<RectangleF> Layout(IList<double> v, RectangleF r)
        {
            var res = new RectangleF[v.Count]; double sum = v.Where(x => x > 0).Sum(); if (sum <= 0 || r.Width <= 0 || r.Height <= 0) return res.ToList();
            double k = r.Width * (double)r.Height / sum; int i = 0; double x0 = r.X, y0 = r.Y, w = r.Width, h = r.Height;
            while (i < v.Count)
            {
                if (v[i] <= 0) { res[i] = new RectangleF((float)x0, (float)y0, 0, 0); i++; continue; }
                double side = Math.Min(w, h), row = 0, worst = double.MaxValue; int j = i; double mx = 0, mn = double.MaxValue;
                for (; j < v.Count; j++)
                {
                    if (v[j] <= 0) continue;
                    double a = v[j] * k, s = row + a, big = Math.Max(mx, a), small = Math.Min(mn, a), q = Math.Max(side * side * big / (s * s), s * s / (side * side * small));
                    if (row > 0 && q > worst) break;
                    worst = q; row = s; mx = big; mn = small;
                }
                double thick = side <= 0 ? 0 : row / side, pos = 0;
                for (int n = i; n < j; n++)
                {
                    double len = thick <= 0 || v[n] <= 0 ? 0 : v[n] * k / thick;
                    res[n] = w >= h ? new RectangleF((float)x0, (float)(y0 + pos), (float)thick, (float)len) : new RectangleF((float)(x0 + pos), (float)y0, (float)len, (float)thick);
                    pos += len;
                }
                if (w >= h) { x0 += thick; w -= thick; } else { y0 += thick; h -= thick; }
                i = j;
            }
            return res.ToList();
        }
    }

    public sealed class TravelView : Panel
    {
        sealed class Cell { public string Path, Name; public long Size, Was; public bool Free, Rest, Leaf; public RectangleF R; }
        sealed class Frame { public Snapshots.Info Info; public Dictionary<string, (long size, int files)> Map; public Dictionary<string, List<string>> Kids; public long Total, FreeB; }
        readonly List<Snapshots.Info> _infos; readonly string _root; string _dir; int _at; Frame _cur, _prev; List<string> _order = new List<string>(); int _seq; List<Cell> _cells = new List<Cell>(); Cell _hot;
        readonly TSlider _time; readonly Label _when; readonly TButton _up; readonly Canvas _map;
        public event Action<string> Status;

        sealed class Canvas : Control
        {
            public Action<Graphics> Draw;
            public Canvas() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); }
            protected override void OnPaint(PaintEventArgs e) => Draw?.Invoke(e.Graphics);
        }

        /// <summary>infos: 오래된 것부터</summary>
        public TravelView(string root, List<Snapshots.Info> infos)
        {
            var t = T.Cur; _root = _dir = root; _infos = infos; BackColor = t.Surface; Dock = DockStyle.Fill;
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = t.Surface, Padding = new Padding(T.Dpi(8), T.Dpi(6), T.Dpi(8), T.Dpi(4)) };
            _up = new TButton("위로"); _up.Click += (s, e) => Out();
            _time = new TSlider(0, Math.Max(0, infos.Count - 1), 360) { Format = v => (v + 1) + " / " + _infos.Count, AccessibleName = I18n.T("시간") };
            _when = new Label { AutoSize = true, ForeColor = t.Text, Font = t.Bold, BackColor = Color.Transparent, Margin = new Padding(T.Dpi(8), T.Dpi(7), 0, 0) };
            bar.Controls.AddRange(new Control[] { _up, _time, _when });
            _map = new Canvas { Dock = DockStyle.Fill, Draw = Paint_, TabStop = true }; Controls.Add(_map); Controls.Add(bar);
            _map.Resize += (s, e) => Lay(); _map.MouseMove += (s, e) => Hover(e.Location); _map.MouseLeave += (s, e) => { _hot = null; Say(); _map.Invalidate(); };
            _map.MouseClick += (s, e) => { _map.Focus(); if (e.Button == MouseButtons.Right) { Out(); return; } var c = _cells.LastOrDefault(x => !x.Leaf && x.R.Contains(e.Location)); if (c != null && !c.Free && !c.Rest && _cur.Kids.ContainsKey(c.Path)) { _dir = c.Path; Order(); Lay(); Say(); } };
            _map.KeyDown += (s, e) => { if (e.KeyCode == Keys.Back) Out(); };
            _map.PreviewKeyDown += (s, e) => { if (e.KeyCode == Keys.Left) { _time.Value--; e.IsInputKey = true; } else if (e.KeyCode == Keys.Right) { _time.Value++; e.IsInputKey = true; } };
            _time.ValueChanged += (s, e) => Go(_time.Value);
            _at = -1; _time.Value = infos.Count - 1; if (_at < 0) Go(infos.Count - 1);
        }
        public void Out() { if (_dir.Equals(_root, StringComparison.OrdinalIgnoreCase)) return; _dir = Path.GetDirectoryName(_dir) ?? _root; Order(); Lay(); Say(); }
        static Frame Load(Snapshots.Info i)
        {
            var f = new Frame { Info = i, Map = Snapshots.Load(i), Kids = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase) }; (f.Total, f.FreeB) = Snapshots.Space(i);
            foreach (var p in f.Map.Keys) { var par = Path.GetDirectoryName(p); if (par == null) continue; if (!f.Kids.TryGetValue(par, out var l)) f.Kids[par] = l = new List<string>(); l.Add(p); }
            return f;
        }
        async void Go(int i)
        {
            if (i == _at || i < 0 || i >= _infos.Count) return; _at = i; int seq = ++_seq;
            _when.Text = _infos[i].ToString();
            try
            {
                Frame have = _cur, have2 = _prev;
                Frame Take(int n) => n < 0 ? null : have?.Info == _infos[n] ? have : have2?.Info == _infos[n] ? have2 : Load(_infos[n]);
                var r = await Task.Run(() => (Take(i), Take(i - 1)));
                if (seq != _seq || IsDisposed) return;
                _cur = r.Item1; _prev = r.Item2; if (!_cur.Map.ContainsKey(_dir)) _dir = _root;
                Order(); Lay(); Say();
            }
            catch (Exception ex) { if (!IsDisposed) Status?.Invoke(ex.Message); }
        }
        /// <summary>자리 차례: 이미 놓인 것은 그대로, 새 것은 뒤에</summary>
        string _orderOf;
        void Order()
        {
            if (_cur == null) return; if (_orderOf != _dir) { _order.Clear(); _orderOf = _dir; }
            var now = _cur.Kids.TryGetValue(_dir, out var l) ? l : new List<string>(); var have = new HashSet<string>(_order, StringComparer.OrdinalIgnoreCase);
            _order.AddRange(now.Where(p => !have.Contains(p)).OrderByDescending(p => _cur.Map[p].size));
        }
        long Was(string p) => _prev == null ? -1 : _prev.Map.TryGetValue(p, out var o) ? o.size : 0;
        void Lay()
        {
            _cells = new List<Cell>(); _hot = null; if (_cur == null) { _map.Invalidate(); return; }
            long size = _cur.Map.TryGetValue(_dir, out var d) ? d.size : 0; var list = new List<Cell>();
            foreach (var p in _order) if (_cur.Map.TryGetValue(p, out var v)) list.Add(new Cell { Path = p, Name = Path.GetFileName(p), Size = v.size, Was = Was(p) });
            long rest = size - list.Sum(c => c.Size); if (rest > 0) list.Add(new Cell { Path = _dir, Name = I18n.T("그 밖의 파일"), Size = rest, Was = -1, Rest = true });
            if (_dir.Length <= 3 && _cur.Total > 0)
            {
                // 훑지 못한 곳(권한 · 시스템)까지 더해 디스크 전체 = 네모 전체
                long hidden = _cur.Total - _cur.FreeB - size; if (hidden > _cur.Total / 200) list.Add(new Cell { Name = I18n.T("훑지 못한 곳"), Size = hidden, Was = -1, Rest = true });
                list.Add(new Cell { Name = I18n.T("빈 공간"), Size = _cur.FreeB, Was = _prev != null && _prev.Total > 0 ? _prev.FreeB : -1, Free = true });
            }
            var rs = Treemap.Layout(list.Select(c => (double)c.Size).ToList(), new RectangleF(T.Dpi(2), T.Dpi(2), _map.Width - T.Dpi(4), _map.Height - T.Dpi(4)));
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i]; c.R = rs[i]; if (c.R.Width < 2 || c.R.Height < 2) continue; _cells.Add(c);
                int head = T.Fh(20); if (c.Free || c.Rest || c.R.Width < T.Dpi(90) || c.R.Height < head + T.Dpi(40) || !_cur.Kids.TryGetValue(c.Path, out var ks)) continue;
                var ins = new RectangleF(c.R.X + T.Dpi(3), c.R.Y + head, c.R.Width - T.Dpi(6), c.R.Height - head - T.Dpi(3)); var ord = ks.OrderByDescending(p => _cur.Map[p].size).ToList();
                var vals = ord.Select(p => (double)_cur.Map[p].size).ToList(); vals.Add(Math.Max(0, c.Size - vals.Sum())); var sub = Treemap.Layout(vals, ins);
                for (int n = 0; n < ord.Count; n++) if (sub[n].Width >= 4 && sub[n].Height >= 4) _cells.Add(new Cell { Path = ord[n], Name = Path.GetFileName(ord[n]), Size = _cur.Map[ord[n]].size, Was = Was(ord[n]), Leaf = true, R = sub[n] });
            }
            _up.Enabled = !_dir.Equals(_root, StringComparison.OrdinalIgnoreCase); _map.Invalidate();
        }
        Color Fill(Cell c)
        {
            var t = T.Cur; if (c.Free) return t.Surface; var b = Kit.Mix(t.Surface2, t.SubText, c.Leaf ? 0.10 : 0.04); if (c.Rest || c.Was < 0) return b;
            double d = (c.Size - c.Was) / (double)Math.Max(1, Math.Max(c.Size, c.Was)); if (Math.Abs(d) < 0.01) return b;
            return Kit.Mix(b, d > 0 ? t.Warn : t.Good, Math.Min(0.55, 0.14 + Math.Abs(d) * 0.6));
        }
        void Paint_(Graphics g)
        {
            var t = T.Cur; using (var b = new SolidBrush(t.Surface)) g.FillRectangle(b, _map.ClientRectangle);
            if (_cur == null) { TextRenderer.DrawText(g, I18n.T("기록을 읽는 중…"), t.Font, _map.ClientRectangle, t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            foreach (var c in _cells)
            {
                var r = Rectangle.Round(RectangleF.Inflate(c.R, -0.5f, -0.5f)); if (r.Width < 1 || r.Height < 1) continue;
                using (var b = new SolidBrush(Fill(c))) g.FillRectangle(b, r);
                if (c.Free) using (var h = new System.Drawing.Drawing2D.HatchBrush(System.Drawing.Drawing2D.HatchStyle.LightUpwardDiagonal, t.Border, t.Surface)) g.FillRectangle(h, r);
                using (var p = new Pen(c == _hot ? t.Accent : t.Border, c == _hot ? T.Dpi(2) : 1)) g.DrawRectangle(p, r);
                if (r.Width < T.Dpi(46) || r.Height < T.Fh(18)) continue;
                string s = c.Name + "  " + Kit.Size(c.Size); var f = c.Leaf ? t.Small : t.Bold; var tr = new Rectangle(r.X + T.Dpi(4), r.Y + T.Dpi(1), r.Width - T.Dpi(6), T.Fh(18));
                if (c.Free) { using (var b = new SolidBrush(t.Surface)) { var w = TextRenderer.MeasureText(s, f).Width; g.FillRectangle(b, tr.X, tr.Y, Math.Min(tr.Width, w), tr.Height); } }
                TextRenderer.DrawText(g, s, f, tr, t.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
            }
        }
        void Hover(Point p) { var c = _cells.LastOrDefault(x => x.R.Contains(p)); if (c == _hot) return; _hot = c; Say(); _map.Invalidate(); }
        void Say()
        {
            if (_cur == null) return; var c = _hot; string D(long now, long was) => was < 0 ? "" : "  (" + I18n.F("바로 앞 기록보다 {0}", Growth.Signed(now - was)) + ")";
            if (c != null) { Status?.Invoke((c.Free || c.Rest ? c.Name : c.Path) + " · " + Kit.Size(c.Size) + D(c.Size, c.Was)); return; }
            long size = _cur.Map.TryGetValue(_dir, out var d) ? d.size : 0;
            Status?.Invoke(_dir + " · " + Kit.Size(size) + D(size, _dir == _root && _prev == null ? -1 : Was(_dir)) + (_cur.Total == 0 && _dir.Length <= 3 ? "  ·  " + I18n.T("예전 버전의 기록이라 빈 공간은 적혀 있지 않습니다") : "") + "  ·  " + I18n.T("누르면 들어가고, 오른쪽 클릭으로 나옵니다"));
        }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); if (Parent != null) Say(); }
    }
}
