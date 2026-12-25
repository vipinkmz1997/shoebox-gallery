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
    /// <summary>Draws one picture with fluid zoom and pan, plus the crop frame.</summary>
    sealed class Stage : FrameworkElement
    {
        BitmapSource bmp; int nw = 1, nh = 1; double s = 1, x, y, ts = 1, tx, ty; bool fit = true, running; double lastT; readonly Stopwatch clock = Stopwatch.StartNew();
        Point grab, last; bool drag, moved; Vector vel; double lastMove; public Thickness Inset = new Thickness(0);
        public event Action NeedFull, ZoomChanged, EmptyClick, DoubleTap; public event Action<int> Swipe; public event Action CropChanged;
        // crop
        public bool Cropping; public Rect Crop = new Rect(0, 0, 1, 1); public double CropAspect; int handle = -1; Rect cropAt;

        public Stage() { ClipToBounds = true; SizeChanged += (a, b) => { if (fit) Fit(false); else { Bound(); Kick(); } }; }
        double Dpi { get { return UI.Dpi(this); } }
        public BitmapSource Bitmap { get { return bmp; } }
        public double Zoom { get { return ts * Dpi; } }
        public bool IsFit { get { return fit; } }
        double FitScale()
        {
            double w = Math.Max(10, ActualWidth - Inset.Left - Inset.Right), h = Math.Max(10, ActualHeight - Inset.Top - Inset.Bottom); if (Cropping) { w -= 40; h -= 40; } return Math.Min(Math.Min(w / nw, h / nh), Cropping ? 8 : 1 / Dpi);
        }
        public Rect ImageRect { get { return new Rect(x, y, nw * s, nh * s); } }

        /// <summary>Shows a new picture. from = the tile it grows out of, if any.</summary>
        public void Show(BitmapSource b, int w, int h, Rect? from)
        {
            bmp = b; nw = Math.Max(1, w); nh = Math.Max(1, h); vel = new Vector(); fit = true; Fit(false);
            if (from.HasValue && !from.Value.IsEmpty && SystemParameters.ClientAreaAnimation) { var r = from.Value; s = Math.Max(r.Width / nw, r.Height / nh); x = r.X + (r.Width - nw * s) / 2; y = r.Y + (r.Height - nh * s) / 2; Kick(); }
            InvalidateVisual(); if (ZoomChanged != null) ZoomChanged();
        }
        /// <summary>Swaps in a sharper or edited version without disturbing the view.</summary>
        public void Update(BitmapSource b, int w, int h)
        {
            bmp = b; if (w != nw || h != nh) { double old = nw * ts, oh = nh * ts, cx = tx + old / 2, cy = ty + oh / 2; nw = Math.Max(1, w); nh = Math.Max(1, h); if (fit) Fit(false); else { tx = x = cx - nw * ts / 2; ty = y = cy - nh * ts / 2; } }
            InvalidateVisual(); Check();
        }
        public void Clear() { bmp = null; InvalidateVisual(); }
        public void Refit(bool smooth) { fit = true; Fit(smooth); }
        void Fit(bool smooth)
        {
            ts = FitScale(); tx = Math.Round(Inset.Left + (ActualWidth - Inset.Left - Inset.Right - nw * ts) / 2); ty = Math.Round(Inset.Top + (ActualHeight - Inset.Top - Inset.Bottom - nh * ts) / 2); fit = true;
            if (smooth) Kick(); else { s = ts; x = tx; y = ty; InvalidateVisual(); } if (ZoomChanged != null) ZoomChanged();
        }
        public void ZoomTo(double pixelZoom, Point? at)
        {
            if (Cropping) return; var c = at ?? new Point(ActualWidth / 2, ActualHeight / 2); double f = FitScale(), n = Math.Max(Math.Min(f, .05), Math.Min(32 / Dpi, pixelZoom / Dpi)); if (n <= f * 1.001 && n < ts) { Fit(true); return; }
            tx = c.X - (c.X - tx) * n / ts; ty = c.Y - (c.Y - ty) * n / ts; ts = n; fit = false; vel = new Vector(); Bound(); Kick(); Check(); if (ZoomChanged != null) ZoomChanged();
        }
        public void ZoomStep(bool up, Point? at) { ZoomTo(Zoom * (up ? 1.25 : 1 / 1.25), at); }
        public void Toggle(Point? at) { if (fit && Zoom < .99) ZoomTo(1, at); else if (fit) ZoomTo(Zoom * 2.5, at); else Fit(true); }
        void Bound()
        {
            double w = nw * ts, h = nh * ts, L = Inset.Left, R = ActualWidth - Inset.Right, U = 0, D = ActualHeight; tx = w <= R - L ? L + (R - L - w) / 2 : Math.Min(L, Math.Max(R - w, tx)); ty = h <= D - U ? U + (D - U - h) / 2 : Math.Min(U, Math.Max(D - h, ty));
        }
        void Check() { if (bmp != null && bmp.PixelWidth < nw && nw * ts * Dpi > bmp.PixelWidth * 1.03 && NeedFull != null) NeedFull(); }
        void Kick() { if (running) return; running = true; lastT = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Step; }
        void Step(object o, EventArgs e)
        {
            double t = clock.Elapsed.TotalSeconds, dt = Math.Min(.05, t - lastT); lastT = t;
            if (!drag && vel.Length > 20) { tx += vel.X * dt; ty += vel.Y * dt; vel *= Math.Exp(-dt * 5); Bound(); } else if (!drag) vel = new Vector();
            double k = SystemParameters.ClientAreaAnimation && !drag ? 1 - Math.Exp(-dt * 20) : 1; s += (ts - s) * k; x += (tx - x) * k; y += (ty - y) * k;
            if (Math.Abs(ts - s) * nw < .3 && Math.Abs(tx - x) < .3 && Math.Abs(ty - y) < .3 && vel.Length <= 20) { s = ts; x = tx; y = ty; if (!drag) { running = false; CompositionTarget.Rendering -= Step; } } InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); if (bmp == null) return; double px = nw * s * Dpi / bmp.PixelWidth;
            RenderOptions.SetBitmapScalingMode(this, px >= 4 && bmp.PixelWidth >= nw ? BitmapScalingMode.NearestNeighbor : px < .8 && !running ? BitmapScalingMode.HighQuality : BitmapScalingMode.Linear);
            var r = ImageRect; dc.DrawImage(bmp, r); if (Cropping) DrawCrop(dc, r);
        }

        // ---- crop ------------------------------------------------------------------
        static readonly Brush Veil = T.B("#A8000000"); static readonly Pen Edge = P(Brushes.White, 1.5), Third = P(T.B("#70FFFFFF"), 1), Grip = P(Brushes.White, 4);
        static Pen P(Brush b, double w) { var p = new Pen(b, w); p.Freeze(); return p; }
        Rect CropPx() { var r = ImageRect; return new Rect(r.X + Crop.X * r.Width, r.Y + Crop.Y * r.Height, Crop.Width * r.Width, Crop.Height * r.Height); }
        void DrawCrop(DrawingContext dc, Rect r)
        {
            var c = CropPx(); var g = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(r), new RectangleGeometry(c)); dc.DrawGeometry(Veil, null, g);
            for (int i = 1; i < 3; i++) { dc.DrawLine(Third, new Point(c.X + c.Width * i / 3, c.Y), new Point(c.X + c.Width * i / 3, c.Bottom)); dc.DrawLine(Third, new Point(c.X, c.Y + c.Height * i / 3), new Point(c.Right, c.Y + c.Height * i / 3)); }
            dc.DrawRectangle(null, Edge, c); const double k = 18; Action<Point, double, double> L = (p, a, b) => { dc.DrawLine(Grip, new Point(p.X - Math.Sign(a) * 2, p.Y), new Point(p.X + a, p.Y)); dc.DrawLine(Grip, p, new Point(p.X, p.Y + b)); };
            L(c.TopLeft, k, k); L(c.TopRight, -k, k); L(c.BottomLeft, k, -k); L(c.BottomRight, -k, -k);
        }
        public void SetCropAspect(double a) { CropAspect = a; if (a > 0) { double q = a * nh / nw, w = Math.Min(1, q), h = w / q; Crop = new Rect((1 - w) / 2, (1 - h) / 2, w, h); } InvalidateVisual(); if (CropChanged != null) CropChanged(); }
        int CropHit(Point p)
        {   // bits: 1 left, 2 right, 4 top, 8 bottom; 16 move
            var c = CropPx(); const double g = 16; if (p.X < c.X - g || p.X > c.Right + g || p.Y < c.Y - g || p.Y > c.Bottom + g) return -1; int h = 0; if (Math.Abs(p.X - c.X) < g) h |= 1; else if (Math.Abs(p.X - c.Right) < g) h |= 2; if (Math.Abs(p.Y - c.Y) < g) h |= 4; else if (Math.Abs(p.Y - c.Bottom) < g) h |= 8; return h == 0 ? 16 : h;
        }
        void CropDrag(Point p)
        {
            var r = ImageRect; double dx = (p.X - grab.X) / r.Width, dy = (p.Y - grab.Y) / r.Height; var c = cropAt; const double min = .03;
            if (handle == 16) { Crop = new Rect(Math.Max(0, Math.Min(1 - c.Width, c.X + dx)), Math.Max(0, Math.Min(1 - c.Height, c.Y + dy)), c.Width, c.Height); return; }
            double l = c.X, t = c.Y, R = c.Right, b = c.Bottom; if ((handle & 1) != 0) l = Math.Max(0, Math.Min(R - min, l + dx)); if ((handle & 2) != 0) R = Math.Min(1, Math.Max(l + min, R + dx)); if ((handle & 4) != 0) t = Math.Max(0, Math.Min(b - min, t + dy)); if ((handle & 8) != 0) b = Math.Min(1, Math.Max(t + min, b + dy));
            if (CropAspect > 0)
            {
                double q = CropAspect * nh / nw, w = R - l, h = b - t; if ((handle & 3) == 0) w = h * q; else h = w / q;
                double maxW = (handle & 1) != 0 ? c.Right : 1 - c.X, maxH = (handle & 4) != 0 ? c.Bottom : 1 - c.Y, k = Math.Min(1, Math.Min(maxW / w, maxH / h)); w *= k; h *= k;
                if ((handle & 1) != 0) l = c.Right - w; else { l = c.X; } if ((handle & 4) != 0) t = c.Bottom - h; else t = c.Y; R = l + w; b = t + h;
            }
            Crop = new Rect(l, t, R - l, b - t);
        }

        // ---- input ------------------------------------------------------------------
        protected override void OnMouseWheel(MouseWheelEventArgs e) { ZoomTo(Zoom * Math.Pow(1.0018, e.Delta), e.GetPosition(this)); e.Handled = true; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var p = e.GetPosition(this); if (Cropping) { handle = CropHit(p); if (handle > 0) { grab = p; cropAt = Crop; CaptureMouse(); } e.Handled = true; return; }
            if (e.ClickCount == 2) { if (ImageRect.Contains(p)) Toggle(p); if (DoubleTap != null) DoubleTap(); return; }
            grab = last = p; moved = false; drag = true; vel = new Vector(); lastMove = clock.Elapsed.TotalSeconds; CaptureMouse();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (Cropping)
            {
                if (handle > 0 && e.LeftButton == MouseButtonState.Pressed) { CropDrag(p); InvalidateVisual(); if (CropChanged != null) CropChanged(); return; }
                int h = CropHit(p); Cursor = h == 5 || h == 10 ? Cursors.SizeNWSE : h == 6 || h == 9 ? Cursors.SizeNESW : h == 1 || h == 2 ? Cursors.SizeWE : h == 4 || h == 8 ? Cursors.SizeNS : h == 16 ? Cursors.SizeAll : null; return;
            }
            if (!drag) return; if (!moved && (p - grab).Length < 4) return; moved = true; double t = clock.Elapsed.TotalSeconds, dt = Math.Max(.001, t - lastMove); var d = p - last; last = p; lastMove = t;
            if (fit) { x = tx + (p.X - grab.X) * .6; InvalidateVisual(); return; }
            vel = vel * .6 + d / dt * .4; tx += d.X; ty += d.Y; Bound(); Kick();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            handle = -1; if (!drag) { ReleaseMouseCapture(); return; } drag = false; ReleaseMouseCapture(); var p = e.GetPosition(this);
            if (!moved) { if (!ImageRect.Contains(p) && EmptyClick != null) EmptyClick(); return; }
            if (fit) { double d = p.X - grab.X; if (Math.Abs(d) > 90 && Swipe != null) Swipe(d < 0 ? 1 : -1); Kick(); return; } if (clock.Elapsed.TotalSeconds - lastMove > .08) vel = new Vector(); Kick();
        }
        protected override void OnLostMouseCapture(MouseEventArgs e) { drag = false; handle = -1; }
    }

    /// <summary>The filmstrip under the picture.</summary>
    sealed class Strip : FrameworkElement
    {
        const double CW = 74, CH = 56; IList<Photo> items = new Photo[0]; int cur; double off, target; bool run; public event Action<int> Pick;
        public Strip() { Height = 72; ClipToBounds = true; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear); Thumbs.Ready += InvalidateVisual; SizeChanged += (a, b) => InvalidateVisual(); }
        public void Detach() { Thumbs.Ready -= InvalidateVisual; }
        public void Set(IList<Photo> l, int i) { bool same = ReferenceEquals(l, items); items = l; cur = i; target = i * CW; if (!same || Math.Abs(off - target) > CW * 30) off = target; if (!run && off != target) { run = true; CompositionTarget.Rendering += Step; } InvalidateVisual(); }
        void Step(object s, EventArgs e) { off += (target - off) * .22; if (Math.Abs(off - target) < .5) { off = target; run = false; CompositionTarget.Rendering -= Step; } InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth; dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); if (items.Count == 0 || W < 10) return; double x0 = W / 2 - CW / 2 - off; int a = Math.Max(0, (int)Math.Floor(-x0 / CW)), b = Math.Min(items.Count - 1, (int)Math.Ceiling((W - x0) / CW)); 
            for (int i = a; i <= b; i++)
            {
                var p = items[i]; double age; var bmp = Thumbs.Peek(p, out age); var r = new Rect(Math.Round(x0 + i * CW) + 2, 8, CW - 4, CH); if (i != cur) dc.PushOpacity(.62);
                if (bmp == null) dc.DrawRectangle(T.B("#2A2829"), null, r); else { dc.PushClip(new RectangleGeometry(r)); double q = Math.Max(r.Width / bmp.Width, r.Height / bmp.Height), w = bmp.Width * q, h = bmp.Height * q; dc.DrawImage(bmp, new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h)); dc.Pop(); }
                if (i != cur) dc.Pop(); else dc.DrawRectangle(null, new Pen(Brushes.White, 2), new Rect(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2));
                if (p.Star) dc.DrawEllipse(T.B("#FFC145"), null, new Point(r.Right - 7, r.Y + 7), 3.5, 3.5);
            }
            Thumbs.Want(0, Enumerable.Range(a, Math.Max(0, b - a + 1)).OrderBy(i => Math.Abs(i - cur)).Select(i => items[i]).ToList());
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { int i = (int)Math.Floor((e.GetPosition(this).X - (ActualWidth / 2 - CW / 2 - off)) / CW); if (i >= 0 && i < items.Count && Pick != null) Pick(i); e.Handled = true; }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { int i = Math.Max(0, Math.Min(items.Count - 1, cur + (e.Delta < 0 ? 1 : -1))); if (i != cur && Pick != null) Pick(i); e.Handled = true; }
    }
}
