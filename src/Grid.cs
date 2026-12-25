using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoebox
{
    /// <summary>
    /// The contact sheet. One element draws only the rows on screen, so 100 photos and 100,000 photos cost the same per frame.
    /// </summary>
    sealed class PhotoGrid : FrameworkElement
    {
        struct Row { public double Y, H; public int Sec, Start, Count; public bool Head; }
        const double Gap = 4, HeadH = 58, Bar = 18, PadL = 16;
        List<Section> secs = new List<Section>(); readonly List<Row> rows = new List<Row>(); readonly List<Photo> flat = new List<Photo>(); readonly List<int> secStart = new List<int>(); readonly List<double> secY = new List<double>();
        double total, y, target, laidW; bool animating; readonly Stopwatch clock = Stopwatch.StartNew(); double lastT;
        public readonly HashSet<Photo> Selected = new HashSet<Photo>(); int cursor = -1, anchor = -1, hover = -1; Point down; bool pressed, band, barDrag, barHover; Point bandEnd; HashSet<Photo> bandBase; bool dragOutside; int collapseTo = -1;
        public double RowH = 170; public string EmptyTitle = "", EmptyText = "";
        public event Action SelectionChanged; public event Action<Photo, Rect> Open; public event Action<Section> PlaySection; public event Action<double> ZoomBy; public event Action ViewMoved;

        public PhotoGrid()
        {
            ClipToBounds = true; Focusable = true; FocusVisualStyle = null; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality); UseLayoutRounding = true;
            Thumbs.Ready += Redraw; T.Changed += Redraw; SizeChanged += (a, b) => Layout(true);
        }
        public IList<Photo> Photos { get { return flat; } }
        public Photo Current { get { return cursor >= 0 && cursor < flat.Count ? flat[cursor] : null; } }
        public void Redraw() { InvalidateVisual(); }

        public void Show(List<Section> s, bool keepPlace)
        {
            var cur = Current; var a = anchor >= 0 && anchor < flat.Count ? flat[anchor] : null; Photo top = null; double off = 0; if (keepPlace) top = TopPhoto(out off);
            collapseTo = -1; pressed = band = false; secs = s; Rebuild(); if (cur != null) cursor = flat.IndexOf(cur); if (a != null) anchor = flat.IndexOf(a);
            if (Selected.Count > 0) { var alive = new HashSet<Photo>(flat); if (Selected.RemoveWhere(p => !alive.Contains(p)) > 0) RaiseSel(); }
            hover = -1; laidW = -1; Layout(false);
            if (top != null) { int i = flat.IndexOf(top); if (i >= 0) { int r = RowOf(i); if (r >= 0) y = target = Clamp(rows[r].Y + off); } else y = target = Clamp(y); }
            else y = target = keepPlace ? Clamp(y) : 0;
            Redraw(); if (ViewMoved != null) ViewMoved();
        }
        void Rebuild() { flat.Clear(); secStart.Clear(); foreach (var s in secs) { secStart.Add(flat.Count); flat.AddRange(s.Items); } }
        public void SetRowHeight(double h) { RowH = h; Layout(true); }

        Photo TopPhoto(out double off)
        {
            off = 0; for (int r = RowAt(y); r >= 0 && r < rows.Count; r++) if (!rows[r].Head) { off = y - rows[r].Y; return flat[rows[r].Start]; }
            return null;
        }
        void Layout(bool keep)
        {
            double w = ActualWidth - PadL - Bar - 4; if (w < 50) return; double off = 0; Photo top = keep && rows.Count > 0 && y > 0 ? TopPhoto(out off) : null; double oldH = RowH; laidW = w;
            rows.Clear(); secY.Clear(); double at = 0;
            for (int s = 0; s < secs.Count; s++)
            {
                secY.Add(at); rows.Add(new Row { Y = at, H = HeadH, Sec = s, Head = true }); at += HeadH; int n = secs[s].Items.Count, b = secStart[s], i = 0;
                while (i < n)
                {
                    double sum = 0; int k = i; while (k < n) { sum += Asp(flat[b + k]); k++; if (sum * RowH + (k - i - 1) * Gap >= w) break; }
                    double h = (w - (k - i - 1) * Gap) / sum; if (h > RowH * 1.25 || (k == n && h > RowH)) h = RowH;
                    rows.Add(new Row { Y = at, H = h, Sec = s, Start = b + i, Count = k - i }); at += h + Gap; i = k;
                }
                at += 14;
            }
            total = at + 20;
            if (top != null) { int r = RowOf(flat.IndexOf(top)); if (r >= 0) y = target = Clamp(rows[r].Y + Math.Min(off, rows[r].H)); } else y = target = Clamp(y);
            Redraw();
        }
        static double Asp(Photo p) { return Math.Max(.45, Math.Min(3.2, p.Aspect)); }
        double Clamp(double v) { return Math.Max(0, Math.Min(v, Math.Max(0, total - ActualHeight))); }
        int RowAt(double v)
        {
            int lo = 0, hi = rows.Count - 1, a = 0; while (lo <= hi) { int m = (lo + hi) / 2; if (rows[m].Y <= v) { a = m; lo = m + 1; } else hi = m - 1; } return rows.Count == 0 ? -1 : a;
        }
        int RowOf(int i)
        {
            if (i < 0) return -1; int lo = 0, hi = rows.Count - 1;
            while (lo <= hi) { int m = (lo + hi) / 2; var r = rows[m]; int start = r.Head ? secStart[r.Sec] : r.Start; if (!r.Head && i >= r.Start && i < r.Start + r.Count) return m; if (r.Head ? i >= start : i >= r.Start) lo = m + 1; else hi = m - 1; }
            return -1;
        }
        Rect TileRect(int i)
        {
            int n = RowOf(i); if (n < 0) return Rect.Empty; var r = rows[n]; double x = PadL; for (int k = r.Start; k < i; k++) x += Asp(flat[k]) * r.H + Gap; return new Rect(x, r.Y - y, Asp(flat[i]) * r.H, r.H);
        }
        int Hit(Point p)
        {
            int n = RowAt(p.Y + y); if (n < 0) return -1; var r = rows[n]; if (r.Head || p.Y + y > r.Y + r.H) return -1; double x = PadL;
            for (int k = r.Start; k < r.Start + r.Count; k++) { double w = Asp(flat[k]) * r.H; if (p.X >= x && p.X < x + w) return k; x += w + Gap; } return -1;
        }
        public Rect RectOf(Photo p) { int i = flat.IndexOf(p); return i < 0 ? Rect.Empty : TileRect(i); }

        // ---- scrolling ---------------------------------------------------------
        public void ScrollTo(double v, bool smooth)
        {
            target = Clamp(v); if (!smooth || !SystemParameters.ClientAreaAnimation) { y = target; Redraw(); if (ViewMoved != null) ViewMoved(); return; }
            if (!animating) { animating = true; lastT = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Step; }
        }
        void Step(object s, EventArgs e)
        {
            double t = clock.Elapsed.TotalSeconds, dt = Math.Min(.05, t - lastT); lastT = t; y += (target - y) * (1 - Math.Exp(-dt * 18));
            if (Math.Abs(target - y) < .4) { y = target; animating = false; CompositionTarget.Rendering -= Step; } Redraw(); if (ViewMoved != null) ViewMoved();
        }
        public bool ScrollToSection(string key) { int i = secs.FindIndex(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)); if (i < 0) return false; ScrollTo(secY[i], false); return true; }
        public bool AtTop { get { return target < 2; } }
        public string TopKey { get { int r = RowAt(y + 40); return r < 0 ? null : secs[rows[r].Sec].Key; } }
        public void Reveal(Photo p, bool select)
        {
            int i = flat.IndexOf(p); if (i < 0) return; cursor = anchor = i; if (select) { Selected.Clear(); Selected.Add(p); RaiseSel(); } Into(i, false);
        }
        void Into(int i, bool smooth)
        {
            int n = RowOf(i); if (n < 0) return; var r = rows[n]; if (r.Y - 50 < target) ScrollTo(r.Y - 50, smooth); else if (r.Y + r.H + 12 > target + ActualHeight) ScrollTo(r.Y + r.H + 12 - ActualHeight, smooth); else Redraw();
        }

        // ---- drawing ------------------------------------------------------------
        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight; dc.DrawRectangle(T.Bg, null, new Rect(0, 0, W, H));
            if (flat.Count == 0)
            {
                var a = UI.Fmt(EmptyTitle, T.Bold, 22, T.Text, 0); dc.DrawText(a, new Point((W - a.Width) / 2, H / 2 - 40));
                var b = UI.Fmt(EmptyText, T.Face, 14, T.Dim, 0); b.TextAlignment = TextAlignment.Center; dc.DrawText(b, new Point(W / 2, H / 2)); Thumbs.Want(1, new Photo[0]); return;
            }
            var vis = new List<Photo>(); bool again = false; int first = RowAt(y); var selPen = new Pen(T.Accent, 3); var hair = new Pen(T.Dim, 1);
            for (int n = first; n >= 0 && n < rows.Count && rows[n].Y < y + H; n++)
            {
                var r = rows[n]; double top = r.Y - y; if (r.Head) { if (n != first) Head(dc, r.Sec, top, W); continue; }
                double x = PadL;
                for (int i = r.Start; i < r.Start + r.Count; i++)
                {
                    var p = flat[i]; double w = Asp(p) * r.H; var box = new Rect(Math.Round(x), Math.Round(top), Math.Round(x + w) - Math.Round(x), Math.Round(top + r.H) - Math.Round(top)); x += w + Gap; vis.Add(p);
                    bool sel = Selected.Contains(p); double age; var bmp = Thumbs.Peek(p, out age); if (sel) { dc.DrawRectangle(T.Raised, null, box); }
                    var pic = sel ? new Rect(box.X + 7, box.Y + 7, Math.Max(1, box.Width - 14), Math.Max(1, box.Height - 14)) : box;
                    if (bmp == null || age < .16) dc.DrawRectangle(T.Placeholder, null, pic);
                    if (bmp != null)
                    {
                        bool fade = age < .16; if (fade) { dc.PushOpacity(Math.Max(.1, age / .16)); again = true; } Image(dc, bmp, pic); if (fade) dc.Pop();
                    }
                    if (sel) dc.DrawRectangle(null, selPen, new Rect(box.X + 1.5, box.Y + 1.5, box.Width - 3, box.Height - 3));
                    if (i == cursor && IsKeyboardFocused && !sel) dc.DrawRectangle(null, hair, new Rect(box.X + .5, box.Y + .5, box.Width - 1, box.Height - 1));
                    Badges(dc, p, pic, i == hover, sel, bmp == null);
                }
            }
            if (first >= 0) Sticky(dc, rows[first].Sec, W);
            // visible first, then two screens ahead, then one behind
            var ahead = new List<Photo>(vis); int last = RowAt(y + H); double dirEnd = y + H * 3;
            for (int n = last + 1; n < rows.Count && rows[n].Y < dirEnd; n++) for (int i = 0; i < rows[n].Count; i++) ahead.Add(flat[rows[n].Start + i]);
            for (int n = first - 1; n >= 0 && rows[n].Y > y - H; n--) for (int i = 0; i < rows[n].Count; i++) ahead.Add(flat[rows[n].Start + i]);
            Thumbs.Want(1, ahead);
            Scrollbar(dc, W, H);
            if (band) { var rc = new Rect(new Point(down.X, down.Y - y), new Point(bandEnd.X, bandEnd.Y - y)); dc.PushOpacity(.18); dc.DrawRectangle(T.Accent, null, rc); dc.Pop(); dc.DrawRectangle(null, new Pen(T.Accent, 1), rc); }
            if (again) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(Redraw));
        }
        static void Image(DrawingContext dc, BitmapSource b, Rect r)
        {   // cover: only extreme panoramas and tall strips ever lose an edge
            double a = b.Width / b.Height, q = r.Width / r.Height; if (Math.Abs(a / q - 1) < .03) { dc.DrawImage(b, r); return; }
            var g = new RectangleGeometry(r); g.Freeze(); dc.PushClip(g); double w = a > q ? r.Height * a : r.Width, h = a > q ? r.Height : r.Width / a; dc.DrawImage(b, new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h)); dc.Pop();
        }
        static readonly Brush Shade = T.B("#99000000"); static readonly Dictionary<string, FormattedText> glyphs = new Dictionary<string, FormattedText>();
        static void Glyph(DrawingContext dc, string g, Brush b, double x, double y, double size)
        {
            string k = g + size + b; FormattedText f; if (!glyphs.TryGetValue(k, out f)) glyphs[k] = f = UI.Fmt(g, T.Icon, size, b, 0); dc.DrawText(f, new Point(x - f.Width / 2, y - f.Height / 2));
        }
        void Badges(DrawingContext dc, Photo p, Rect r, bool hot, bool sel, bool loading)
        {
            if (r.Width < 44) return;
            if (hot || p.Star) { dc.DrawEllipse(Shade, null, new Point(r.Right - 17, r.Y + 17), 12, 12); Glyph(dc, p.Star ? "\uE735" : "\uE734", p.Star ? T.Star : Brushes.White, r.Right - 17, r.Y + 17, 13); }
            if (hot || sel) { dc.DrawEllipse(sel ? T.Accent : Shade, null, new Point(r.X + 17, r.Y + 17), 12, 12); Glyph(dc, "\uE73E", Brushes.White, r.X + 17, r.Y + 17, 11); }
            if (p.Video) { dc.DrawEllipse(Shade, null, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), 19, 19); Glyph(dc, "\uE768", Brushes.White, r.X + r.Width / 2 + 1, r.Y + r.Height / 2, 16); }
            if (p.Edit != null) { dc.DrawEllipse(Shade, null, new Point(r.Right - 17, r.Bottom - 17), 12, 12); Glyph(dc, "\uE70F", Brushes.White, r.Right - 17, r.Bottom - 17, 11); }
            if (hot && r.Width > 110) { double w = r.Width - (p.Edit != null ? 40 : 12); var t = UI.Fmt(p.Name, T.Face, 11.5, Brushes.White, w - 14); dc.DrawRoundedRectangle(Shade, null, new Rect(r.X + 6, r.Bottom - 26, t.Width + 12, 20), 4, 4); dc.DrawText(t, new Point(r.X + 12, r.Bottom - 24)); }
        }
        void Head(DrawingContext dc, int s, double top, double W)
        {
            var a = UI.Fmt(secs[s].Title, T.Bold, 18, T.Text, Math.Max(80, W * .45)); dc.DrawText(a, new Point(PadL, top + 20));
            var b = UI.Fmt(secs[s].Sub, T.Face, 12.5, T.Dim, Math.Max(60, W * .3)); dc.DrawText(b, new Point(PadL + a.Width + 14, top + 26)); HeadButtons(dc, s, top + 26, W);
        }
        void HeadButtons(DrawingContext dc, int s, double at, double W)
        {
            var m = Mouse.GetPosition(this); bool hot = IsMouseOver && m.Y > at - 12 && m.Y < at + 26; if (!hot) return;
            bool all = secs[s].Items.All(Selected.Contains); var t = UI.Fmt(all ? "Clear selection" : "Select all", T.Face, 12.5, m.X > W - 122 ? T.Accent : T.Dim, 0); dc.DrawText(t, new Point(W - Bar - 16 - t.Width, at));
            var u = UI.Fmt("Slideshow", T.Face, 12.5, m.X > W - 210 && m.X <= W - 122 ? T.Accent : T.Dim, 0); dc.DrawText(u, new Point(W - 200, at));
        }
        void Sticky(DrawingContext dc, int s, double W)
        {
            double next = s + 1 < secs.Count ? secY[s + 1] - y : 1e9, top = Math.Min(0, next - 44), own = secY[s] - y; if (own > -14) { dc.DrawRectangle(T.Bg, null, new Rect(0, own, W, HeadH)); Head(dc, s, own, W); return; }
            dc.PushOpacity(.95); dc.DrawRectangle(T.Bg, null, new Rect(0, top, W - Bar, 42)); dc.Pop();
            var a = UI.Fmt(secs[s].Title, T.Bold, 15, T.Text, Math.Max(80, W * .45)); dc.DrawText(a, new Point(PadL, top + 11)); var b = UI.Fmt(secs[s].Sub, T.Face, 12, T.Dim, Math.Max(60, W * .3)); dc.DrawText(b, new Point(PadL + a.Width + 12, top + 14)); HeadButtons(dc, s, top + 13, W);
        }
        void Scrollbar(DrawingContext dc, double W, double H)
        {
            if (total <= H) return; double h = Math.Max(36, H * H / total), at = (H - h) * y / Math.Max(1, total - H); bool big = barHover || barDrag; double w = big ? 8 : 4; dc.PushOpacity(big ? .9 : .5); dc.DrawRoundedRectangle(barDrag ? T.Accent : T.Dim, null, new Rect(W - w - 4, at + 2, w, h - 4), w / 2, w / 2); dc.Pop();
            if (!big) return;
            if (Lib.S.Group != "folder")
            {   // year marks make long timelines jumpable
                string prev = null; double lastAt = -100; for (int s = 0; s < secs.Count; s++) { if (secs[s].Key == prev || secs[s].Key == "") continue; prev = secs[s].Key; double ty = secY[s] / total * H; if (ty - lastAt < 18) continue; lastAt = ty; var yr = UI.Fmt(prev, T.Face, 11, T.Dim, 0); dc.DrawRoundedRectangle(T.Bg, null, new Rect(W - 30 - yr.Width, ty, yr.Width + 8, 16), 4, 4); dc.DrawText(yr, new Point(W - 26 - yr.Width, ty)); }
            }
            if (barDrag) { int r = RowAt(y + 40); if (r < 0) return; var t = UI.Fmt(secs[rows[r].Sec].Title, T.Bold, 14, T.Text, 260); double ty = Math.Max(4, Math.Min(H - 38, at + h / 2 - 17)); dc.DrawRoundedRectangle(T.Raised, new Pen(T.Line, 1), new Rect(W - t.Width - 50, ty, t.Width + 24, 34), 8, 8); dc.DrawText(t, new Point(W - t.Width - 38, ty + 7)); }
        }

        // ---- input -----------------------------------------------------------------
        void RaiseSel() { if (SelectionChanged != null) SelectionChanged(); Redraw(); }
        protected override HitTestResult HitTestCore(PointHitTestParameters p) { return new PointHitTestResult(this, p.HitPoint); }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { if (ZoomBy != null) ZoomBy(e.Delta > 0 ? 1.12 : 1 / 1.12); } else ScrollTo(target - e.Delta * 1.35, true); e.Handled = true;
        }
        int HeaderAt(Point p, out int zone)
        {
            zone = 0; if (rows.Count == 0) return -1; int f = RowAt(y); double own = secY[rows[f].Sec] - y; int s = -1;
            if (own <= -14 && p.Y < 42) s = rows[f].Sec; else { int n = RowAt(p.Y + y); if (n >= 0 && rows[n].Head && p.Y + y < rows[n].Y + HeadH) s = rows[n].Sec; }
            double W = ActualWidth; if (s >= 0 && p.X < W - Bar) zone = p.X > W - 122 ? 1 : p.X > W - 210 ? 2 : 0; return s;
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus(); var p = e.GetPosition(this); e.Handled = true; if (flat.Count == 0) return; double W = ActualWidth;
            if (p.X > W - Bar && total > ActualHeight) { barDrag = true; CaptureMouse(); BarTo(p.Y); return; }
            int zone, s = HeaderAt(p, out zone);
            if (s >= 0)
            {
                if (zone == 1) { var it = secs[s].Items; if (it.All(Selected.Contains)) foreach (var q in it) Selected.Remove(q); else foreach (var q in it) Selected.Add(q); RaiseSel(); return; }
                if (zone == 2) { if (PlaySection != null) PlaySection(secs[s]); return; }
            }
            int i = s >= 0 ? -1 : Hit(p); bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (i >= 0)
            {
                var r = TileRect(i); var ph = flat[i];
                if (r.Width >= 44 && p.X > r.Right - 32 && p.Y < r.Y + 32) { ph.Star = !ph.Star; Lib.Store(ph); Redraw(); return; }
                if (e.ClickCount == 2 && !ctrl) { cursor = i; if (Open != null) Open(ph, r); return; }
                bool check = r.Width >= 44 && p.X < r.X + 32 && p.Y < r.Y + 32; collapseTo = -1;
                if (shift && anchor >= 0) { if (!ctrl) Selected.Clear(); for (int k = Math.Min(anchor, i); k <= Math.Max(anchor, i); k++) Selected.Add(flat[k]); }
                else if (ctrl || check) { if (!Selected.Remove(ph)) Selected.Add(ph); anchor = i; }
                else if (Selected.Contains(ph)) { collapseTo = i; anchor = i; }
                else { Selected.Clear(); Selected.Add(ph); anchor = i; }
                cursor = i; pressed = true; dragOutside = Selected.Contains(ph); down = p; CaptureMouse(); RaiseSel(); return;
            }
            if (!ctrl && !shift) { Selected.Clear(); RaiseSel(); }
            bandBase = new HashSet<Photo>(Selected); pressed = true; dragOutside = false; collapseTo = -1; down = p; CaptureMouse();
        }
        void BarTo(double my) { double H = ActualHeight, h = Math.Max(36, H * H / total); ScrollTo((my - h / 2) / Math.Max(1, H - h) * (total - H), false); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this); if (barDrag) { BarTo(p.Y); return; }
            bool bh = p.X > ActualWidth - Bar; if (bh != barHover) { barHover = bh; Redraw(); }
            if (pressed && e.LeftButton == MouseButtonState.Pressed)
            {
                if (!band && (p - down).Length < 6) return;
                if (dragOutside)
                {
                    pressed = false; collapseTo = -1; ReleaseMouseCapture(); var files = flat.Where(Selected.Contains).Select(q => q.Path).ToArray(); if (files.Length == 0) return;
                    var d = new DataObject(DataFormats.FileDrop, files); d.SetData("ShoeboxPhotos", "1"); try { DragDrop.DoDragDrop(this, d, DragDropEffects.Copy | DragDropEffects.Link); } catch (Exception x) { Lib.Log(x); } return;
                }
                if (!band) { band = true; down.Y += y; }
                if (p.Y < 20) ScrollTo(y - 22, false); else if (p.Y > ActualHeight - 20) ScrollTo(y + 22, false);
                bandEnd = new Point(p.X, p.Y + y); BandSelect(); return;
            }
            int z, hs = HeaderAt(p, out z), h = hs >= 0 ? -1 : Hit(p); if (h != hover || hs >= 0) { hover = h; Redraw(); }
        }
        void BandSelect()
        {
            var r = new Rect(down, bandEnd); Selected.Clear(); Selected.UnionWith(bandBase);
            for (int n = RowAt(r.Top); n >= 0 && n < rows.Count && rows[n].Y < r.Bottom; n++)
            {
                var q = rows[n]; if (q.Head || q.Y + q.H < r.Top) continue; double x = PadL; for (int i = q.Start; i < q.Start + q.Count; i++) { double w = Asp(flat[i]) * q.H; if (x < r.Right && x + w > r.Left) Selected.Add(flat[i]); x += w + Gap; }
            }
            RaiseSel();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (collapseTo >= 0 && collapseTo < flat.Count && pressed) { var ph = flat[collapseTo]; Selected.Clear(); Selected.Add(ph); RaiseSel(); }
            collapseTo = -1; pressed = band = barDrag = false; ReleaseMouseCapture(); Redraw();
        }
        protected override void OnLostMouseCapture(MouseEventArgs e) { pressed = band = barDrag = false; Redraw(); }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; barHover = false; Redraw(); }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            Focus(); int i = Hit(e.GetPosition(this)); if (i < 0) return; cursor = i; if (!Selected.Contains(flat[i])) { Selected.Clear(); Selected.Add(flat[i]); anchor = i; RaiseSel(); }
        }
        public void SelectAll() { Selected.UnionWith(flat); RaiseSel(); }
        public void ClearSelection() { Selected.Clear(); RaiseSel(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (flat.Count == 0) return; bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0, ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0; int to = -1, c = Math.Max(0, cursor);
            switch (e.Key)
            {
                case Key.Left: to = cursor < 0 ? 0 : c - 1; break; case Key.Right: to = cursor < 0 ? 0 : c + 1; break; case Key.Up: to = cursor < 0 ? 0 : Vert(c, -1); break; case Key.Down: to = cursor < 0 ? 0 : Vert(c, 1); break;
                case Key.Home: to = 0; break; case Key.End: to = flat.Count - 1; break;
                case Key.PageDown: ScrollTo(target + ActualHeight * .9, true); e.Handled = true; return; case Key.PageUp: ScrollTo(target - ActualHeight * .9, true); e.Handled = true; return;
                case Key.Enter: if (Current != null && Open != null) Open(Current, TileRect(cursor)); e.Handled = true; return;
                case Key.A: if (ctrl) { SelectAll(); e.Handled = true; } return;
                case Key.Escape: ClearSelection(); return;
            }
            if (to < 0 && e.Key != Key.Left) return; e.Handled = true; to = Math.Max(0, Math.Min(flat.Count - 1, to)); cursor = to; if (!shift || anchor < 0) anchor = to;
            Selected.Clear(); for (int k = Math.Min(anchor, to); k <= Math.Max(anchor, to); k++) Selected.Add(flat[k]); RaiseSel(); Into(to, true);
        }
        int Vert(int i, int dir)
        {
            var r = TileRect(i); double cx = r.X + r.Width / 2; int n = RowOf(i) + dir; while (n >= 0 && n < rows.Count && rows[n].Head) n += dir; if (n < 0 || n >= rows.Count) return i; double x = PadL; int best = rows[n].Start;
            for (int k = rows[n].Start; k < rows[n].Start + rows[n].Count; k++) { best = k; x += Asp(flat[k]) * rows[n].H + Gap; if (x > cx) break; } return best;
        }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { Redraw(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { Redraw(); }
    }
}
