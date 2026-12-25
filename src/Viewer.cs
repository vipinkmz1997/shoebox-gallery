using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoebox
{
    /// <summary>Full-window viewer. Lives inside the library window, or alone when a file is opened from Explorer.</summary>
    sealed partial class Viewer : Grid
    {
        readonly Window win; public readonly bool Quick; readonly Border back = new Border(); public readonly Stage Stage = new Stage(); readonly Strip strip = new Strip();
        readonly Grid top = new Grid { Height = 52, VerticalAlignment = VerticalAlignment.Top }, bottom = new Grid { VerticalAlignment = VerticalAlignment.Bottom }; readonly Border side = new Border { Width = 316, HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed };
        readonly TextBlock title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, sub = new TextBlock { FontSize = 12 }, zoom = new TextBlock { FontSize = 12, Width = 46, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, message = new TextBlock { FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        readonly MediaElement video = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Visibility = Visibility.Collapsed, ScrubbingEnabled = true }; readonly StackPanel vbar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) }; readonly Slider seek = new Slider { Width = 420, Maximum = 1, VerticalAlignment = VerticalAlignment.Center }; readonly TextBlock vtime = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = 12 }; Button playBtn; bool playing, seeking;
        readonly DispatcherTimer idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) }, gifT = new DispatcherTimer(), vtick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        List<KeyValuePair<BitmapSource, int>> gif; int gifI; List<Photo> items = new List<Photo>(); int at; bool full, chrome = true; int shownBox; Button starBtn, editBtn, infoBtn; Point lastMouse; string mode = "";
        public event Action<Photo> Closed; public event Action<Photo> ShowInLibrary; public DateTime? FirstPaint;

        public Viewer(Window w, bool quick)
        {
            win = w; Quick = quick; Focusable = true; FocusVisualStyle = null; Tint(); System.Windows.Documents.TextElement.SetForeground(this, T.B("#F3EFED"));
            back.Background = T.B(quick && Native.HasBackdrop ? "#B0100F10" : "#0E0D0E"); Children.Add(back); Children.Add(Stage); Children.Add(video); Children.Add(message);
            bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); bottom.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); bottom.Children.Add(vbar); Grid.SetRow(strip, 1); bottom.Children.Add(strip); strip.Pick += i => Go(i - at);
            Children.Add(bottom); BuildTop(); Children.Add(top); side.SetResourceReference(Border.BackgroundProperty, "Panel"); Children.Add(side); BuildVideo();
            Stage.NeedFull += () => Request(true); Stage.ZoomChanged += () => zoom.Text = Math.Round(Stage.Zoom * 100) + "%"; Stage.Swipe += d => Go(d); Stage.EmptyClick += () => { if (Quick && !full && mode == "") CloseMe(); };
            Frames.Ready += OnFrame; idle.Tick += (a, b) => { idle.Stop(); if (mode == "" && !IsPopupOpen() && !top.IsMouseOver && !bottom.IsMouseOver) Chrome(false); }; gifT.Tick += (a, b) => NextGif(); Insets(); SizeChanged += (a, b) => { if (Cur != null && NeedBox() > shownBox) Request(false); };
        }
        void Tint()
        {   // photographs are always judged against dark, whichever theme the library uses
            var c = new Dictionary<string, string> { { "Bg", "#0E0D0E" }, { "Panel", "#1B1A1B" }, { "Raised", "#2E2B2D" }, { "Line", "#383537" }, { "Text", "#F3EFED" }, { "Dim", "#A8A19F" }, { "Hover", "#262425" }, { "Accent", "#FF6B4F" }, { "Star", "#FFC145" }, { "Segment", "#4A4648" } }; foreach (var k in c) Resources[k.Key] = T.B(k.Value);
        }
        public Photo Cur { get { return at >= 0 && at < items.Count ? items[at] : null; } }
        bool IsPopupOpen() { return menuOpen; } bool menuOpen;
        void Insets() { double r = side.Visibility == Visibility.Visible ? side.Width : 0; Stage.Inset = full ? new Thickness(0, 0, r, 0) : new Thickness(8, 54, r + 8, 80); top.Margin = bottom.Margin = message.Margin = new Thickness(0, 0, r, 0); video.Margin = new Thickness(0, 54, r, 116); if (Stage.IsFit) Stage.Refit(false); }

        void BuildTop()
        {
            var g = new LinearGradientBrush(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90); top.Background = g; top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new DockPanel { Margin = new Thickness(8, 0, 12, 0) }; var bk = UI.Btn("\uE72B", null, Quick ? "Close (Esc)" : "Back to library (Esc)", CloseMe); DockPanel.SetDock(bk, Dock.Left); left.Children.Add(bk); sub.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); left.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Children = { title, sub } }); left.Background = Brushes.Transparent;
            left.MouseLeftButtonDown += (a, b) => { if (b.ClickCount == 2) win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; else if (!full) try { win.DragMove(); } catch { } }; top.Children.Add(left);
            starBtn = UI.Btn("\uE734", null, "Star (S)", Star); editBtn = UI.Btn("\uE70F", null, "Edit (E)", () => Mode("edit")); infoBtn = UI.Btn("\uE946", null, "Info (I)", () => Mode("info"));
            var more = UI.Btn("\uE712", null, "More", null); more.Click += (a, b) => Menu(more);
            var r = UI.Row(UI.Btn("\uE71F", null, "Zoom out (-)", () => Stage.ZoomStep(false, null)), zoom, UI.Btn("\uE8A3", null, "Zoom in (+)", () => Stage.ZoomStep(true, null)), Gap(), starBtn, UI.Btn("\uE7AD", null, "Rotate (R)", () => Rotate(1)), editBtn, infoBtn, UI.Btn("\uE786", null, "Slideshow (F5)", Slide), UI.Btn("\uE74D", null, "Move to Recycle Bin (Del)", Delete), more, Gap(), UI.Btn("\uE740", null, "Full screen (F11)", Full));
            if (!Quick || true) { r.Children.Add(UI.Btn("\uE921", null, "Minimize", () => win.WindowState = WindowState.Minimized)); r.Children.Add(UI.Btn("\uE8BB", null, "Close", () => { if (Quick) CloseMe(); else win.Close(); })); }
            r.Margin = new Thickness(0, 0, 8, 0); Grid.SetColumn(r, 1); top.Children.Add(r);
        }
        static FrameworkElement Gap() { return new Border { Width = 14 }; }
        void Menu(UIElement near)
        {
            var p = Cur; if (p == null) return; var m = new ContextMenu(); foreach (string k in new[] { "Raised", "Line", "Text", "Dim" }) m.Resources[k] = Resources[k];
            m.Items.Add(UI.Item("Copy picture", "Ctrl+C", Copy)); m.Items.Add(UI.Item("Export a copy...", "Ctrl+E", () => new ExportDlg(win, new List<Photo> { p }).ShowDialog())); m.Items.Add(UI.Item("Print...", "Ctrl+P", Print)); m.Items.Add(new Separator());
            m.Items.Add(UI.Item("Show in Explorer", null, () => Actions.Explore(p))); m.Items.Add(UI.Item("Open with another app...", null, () => Actions.OpenWith(p))); m.Items.Add(UI.Item("Set as desktop background", null, () => Actions.Wallpaper(win, p)));
            if (Quick) { m.Items.Add(new Separator()); m.Items.Add(UI.Item("Open in library", "L", () => { if (ShowInLibrary != null) ShowInLibrary(p); })); }
            m.PlacementTarget = near ?? this; m.Placement = near == null ? System.Windows.Controls.Primitives.PlacementMode.MousePoint : System.Windows.Controls.Primitives.PlacementMode.Bottom; menuOpen = true; m.Closed += (a, b) => menuOpen = false; m.IsOpen = true;
        }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { if (e.OriginalSource == Stage && !Stage.Cropping) { Menu(null); e.Handled = true; } }

        // ---- navigation -----------------------------------------------------------
        public void Open(IEnumerable<Photo> list, Photo p, Rect? from) { items = list.ToList(); at = Math.Max(0, items.IndexOf(p)); Visibility = Visibility.Visible; Focus(); Chrome(true); Load(from); }
        /// <summary>The first picture appears before its folder has been listed; the neighbours arrive here.</summary>
        public void SetSiblings(List<Photo> list) { var c = Cur; int i = list.FindIndex(q => q.Path.Equals(c.Path, StringComparison.OrdinalIgnoreCase)); if (i < 0) return; if (list[i] != c) list[i] = c; items = list; at = i; strip.Set(items, at); Labels(); Request(false); }
        public void Go(int d) { if (Stage.Cropping) EndCrop(false); int n = Math.Max(0, Math.Min(items.Count - 1, at + d)); if (n == at || items.Count == 0) return; Commit(); at = n; Load(null); }
        int NeedBox() { double k = UI.Dpi(this); return (int)Math.Ceiling(Math.Max(64, Math.Max(ActualWidth, ActualHeight) * k)); }
        void Load(Rect? from)
        {
            var p = Cur; if (p == null) { CloseMe(); return; } StopVideo(); gifT.Stop(); gif = null; message.Visibility = Visibility.Collapsed; session = null; strip.Set(items, at); Labels(); shownBox = 0;
            bool enough; var b = Frames.Get(p, NeedBox(), out enough); if (b == null) { double age; b = Thumbs.Peek(p, out age); } int w, h; p.OutSize(out w, out h); if (b != null && p.W <= 0) { w = b.PixelWidth * 4; h = b.PixelHeight * 4; }
            if (b != null) { Stage.Show(b, w, h, from); Painted(); } else Stage.Clear(); fresh = b == null; Request(false); if (p.Video) StartVideo(p); if (Formats.IsGif(p.Path) && p.Edit == null) StartGif(p); if (mode == "info") BuildInfo(); if (mode == "edit") BuildEdit();
        }
        bool fresh;
        void Request(bool wantFull)
        {
            if (Cur == null || ActualWidth < 10) return; int box = NeedBox(); var l = new List<Frames.Req>(); l.Add(new Frames.Req { P = Cur, Box = box }); if (wantFull) l.Add(new Frames.Req { P = Cur, Box = 0 });
            foreach (int d in new[] { 1, -1, 2, 3 }) if (at + d >= 0 && at + d < items.Count && !items[at + d].Cloud) l.Add(new Frames.Req { P = items[at + d], Box = box }); Frames.Want(l); OnFrame(Cur);
        }
        void OnFrame(Photo p)
        {
            if (p != Cur || Visibility != Visibility.Visible || (session != null && session.Live) || gif != null) return; bool ok; var b = Frames.Get(p, NeedBox(), out ok); int w, h; p.OutSize(out w, out h);
            if (b == null) { if (Frames.Failed(p) && !p.Video) { Stage.Clear(); message.Text = File.Exists(p.Path) ? "Windows can't decode this file. It may be damaged or need a codec from the Microsoft Store." : "This file is no longer there."; message.Visibility = Visibility.Visible; } return; }
            if (b == Stage.Bitmap) return; if (p.Video) { w = b.PixelWidth * 4; h = b.PixelHeight * 4; }
            if (fresh) { fresh = false; Stage.Show(b, w, h, null); } else Stage.Update(b, w, h); shownBox = Math.Max(b.PixelWidth, b.PixelHeight) >= Math.Max(w, h) ? int.MaxValue : NeedBox(); Labels(); Painted();
        }
        void Painted() { if (FirstPaint == null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (FirstPaint == null) FirstPaint = DateTime.Now; })); }
        void Labels()
        {
            var p = Cur; if (p == null) return; title.Text = p.Name; int w, h; p.OutSize(out w, out h); sub.Text = p.Date.ToString("d MMM yyyy, HH:mm") + (p.W > 0 && !p.Video ? "   " + w + " x " + h : "") + "   " + (at + 1).ToString("N0") + " of " + items.Count.ToString("N0"); if (Quick) win.Title = p.Name;
            ((TextBlock)starBtn.Content).Text = p.Star ? "\uE735" : "\uE734"; if (p.Star) starBtn.SetResourceReference(Control.ForegroundProperty, "Star"); else starBtn.SetResourceReference(Control.ForegroundProperty, "Text");
        }

        // ---- commands ---------------------------------------------------------------
        void Star() { if (Cur == null) return; Cur.Star = !Cur.Star; Lib.Store(Cur); Labels(); strip.InvalidateVisual(); }
        public void Rotate(int q)
        {
            var p = Cur; if (p == null || p.Video) return; if (session != null) { Push(); session.E.Rotate(q); Live(); return; }
            var e = p.Edit ?? new Edit(); e.Rotate(q); p.Edit = e; Lib.Store(p); int w, h; p.OutSize(out w, out h); if (Stage.Bitmap != null) { var t = new Edit(); t.Rotate(q); Stage.Show(Engine.Apply(Stage.Bitmap, t), w, h, null); } gifT.Stop(); gif = null; Request(false); strip.InvalidateVisual();
        }
        void Delete()
        {
            var p = Cur; if (p == null || !Dlg.Ask(win, "Move to Recycle Bin?", p.Name + " will be removed from this folder. You can restore it from the Recycle Bin.", "Move to Recycle Bin")) return; StopVideo(); Actions.Recycle(win, new List<Photo> { p }); if (File.Exists(p.Path)) return;
            items.RemoveAt(at); if (at >= items.Count) at--; if (items.Count == 0) CloseMe(); else Load(null);
        }
        void Copy() { var p = Cur; if (p == null) return; Actions.Copy(new List<Photo> { p }, Stage.Bitmap); Toast("Copied"); }
        void Print() { if (Cur != null) Actions.Print(win, Cur); }
        void Slide() { if (items.Count == 0) return; StopVideo(); var s = new Slideshow(items, at); s.Closed += (a, b) => { win.Activate(); Focus(); if (s.Index != at) { Commit(); at = s.Index; Load(null); } }; s.Show(); }
        WindowState wasState; Rect was;
        public void Full()
        {
            full = !full; var c = System.Windows.Shell.WindowChrome.GetWindowChrome(win); if (full) { wasState = win.WindowState; win.WindowState = WindowState.Normal; was = new Rect(win.Left, win.Top, win.Width, win.Height); win.ResizeMode = ResizeMode.NoResize; win.WindowState = WindowState.Maximized; win.Topmost = true; } else { win.Topmost = false; win.ResizeMode = ResizeMode.CanResize; win.WindowState = WindowState.Normal; win.Left = was.X; win.Top = was.Y; win.Width = was.Width; win.Height = was.Height; win.WindowState = wasState; }
            back.Background = T.B(full ? "#000000" : Quick && Native.HasBackdrop ? "#B0100F10" : "#0E0D0E"); Insets(); Chrome(true);
        }
        public bool IsFull { get { return full; } }
        public void CloseMe() { if (Stage.Cropping) { EndCrop(false); return; } Commit(); if (full) Full(); StopVideo(); gifT.Stop(); idle.Stop(); Cursor = null; if (mode != "") Mode(mode); Frames.Want(new Frames.Req[0]); Thumbs.Want(0, new Photo[0]); if (!Quick) Visibility = Visibility.Collapsed; if (Closed != null) Closed(Cur); }
        public void Dispose() { Frames.Ready -= OnFrame; strip.Detach(); }
        void Chrome(bool on)
        {
            idle.Stop(); if (on) idle.Start(); if (on == chrome) return; chrome = on; UI.Fade(top, on ? 1 : 0, on ? 90 : 350); UI.Fade(bottom, on ? 1 : 0, on ? 90 : 350); top.IsHitTestVisible = bottom.IsHitTestVisible = on; Cursor = on || !full ? null : Cursors.None;
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e) { var p = e.GetPosition(this); if ((p - lastMouse).Length > 2) { lastMouse = p; Chrome(true); } }
        void Toast(string s) { message.Text = s; message.Visibility = Visibility.Visible; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) }; t.Tick += (a, b) => { t.Stop(); if (message.Text == s) message.Visibility = Visibility.Collapsed; }; t.Start(); }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox) { if (e.Key == Key.Escape) { Focus(); e.Handled = true; } return; } bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0; e.Handled = true;
            if (Keyboard.FocusedElement is Slider && (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down)) { e.Handled = false; return; }
            if (Keyboard.FocusedElement is Button && Keyboard.FocusedElement != this && (e.Key == Key.Space || e.Key == Key.Enter)) { e.Handled = false; return; }
            if (ctrl) switch (e.Key) { case Key.C: Copy(); return; case Key.P: Print(); return; case Key.E: if (Cur != null) new ExportDlg(win, new List<Photo> { Cur }).ShowDialog(); return; case Key.Z: Undo(); return; case Key.Y: Redo(); return; case Key.S: SaveMenu(); return; case Key.W: CloseMe(); return; }
            switch (e.Key)
            {
                case Key.Right: case Key.PageDown: case Key.Down: Go(1); break; case Key.Left: case Key.PageUp: case Key.Up: Go(-1); break; case Key.Home: Go(-at); break; case Key.End: Go(items.Count); break;
                case Key.Escape: if (Stage.Cropping) EndCrop(false); else if (mode != "") Mode(mode); else if (full) Full(); else CloseMe(); break; case Key.Enter: if (Stage.Cropping) EndCrop(true); else Full(); break; case Key.F11: case Key.F: Full(); break; case Key.F5: Slide(); break;
                case Key.Space: if (Cur != null && Cur.Video) PlayPause(); else Go(1); break; case Key.S: Star(); break; case Key.R: Rotate(shift ? -1 : 1); break; case Key.E: Mode("edit"); break; case Key.I: Mode("info"); break; case Key.L: if (Quick && ShowInLibrary != null) ShowInLibrary(Cur); break; case Key.Delete: Delete(); break;
                case Key.OemPlus: case Key.Add: Stage.ZoomStep(true, null); break; case Key.OemMinus: case Key.Subtract: Stage.ZoomStep(false, null); break; case Key.D0: case Key.NumPad0: Stage.Refit(true); break; case Key.D1: case Key.NumPad1: Stage.ZoomTo(1, null); break;
                default: e.Handled = false; break;
            }
        }

        // ---- GIF and video ------------------------------------------------------------
        void StartGif(Photo p) { Task.Run(() => { try { return Gif.Load(p.Path); } catch { return null; } }).ContinueWith(t => { if (p != Cur || p.Edit != null || t.Result == null || t.Result.Count < 2) return; gif = t.Result; gifI = 0; NextGif(); }, TaskScheduler.FromCurrentSynchronizationContext()); }
        void NextGif() { if (gif == null) { gifT.Stop(); return; } var f = gif[gifI++ % gif.Count]; Stage.Update(f.Key, f.Key.PixelWidth, f.Key.PixelHeight); gifT.Interval = TimeSpan.FromMilliseconds(f.Value); gifT.Start(); }
        void BuildVideo()
        {
            playBtn = UI.Btn("\uE769", null, "Play or pause (Space)", PlayPause); vbar.Children.Add(playBtn); vbar.Children.Add(seek); vbar.Children.Add(vtime); Button mute = null; mute = UI.Btn("\uE767", null, "Mute", () => { video.IsMuted = !video.IsMuted; ((TextBlock)mute.Content).Text = video.IsMuted ? "\uE74F" : "\uE767"; }); vbar.Children.Add(mute);
            video.MediaOpened += (a, b) => { Stage.Visibility = Visibility.Hidden; vtick.Start(); }; video.MediaEnded += (a, b) => { video.Position = TimeSpan.Zero; video.Pause(); playing = false; Glyph(); };
            video.MediaFailed += (a, b) => { StopVideo(); message.Text = "This video needs another player. Use More, then Open with another app."; message.Visibility = Visibility.Visible; }; video.MouseLeftButtonUp += (a, b) => PlayPause();
            vtick.Tick += (a, b) => { if (!video.NaturalDuration.HasTimeSpan) return; var d = video.NaturalDuration.TimeSpan; seeking = true; if (!seek.IsMouseCaptureWithin) seek.Value = d.TotalSeconds > 0 ? video.Position.TotalSeconds / d.TotalSeconds : 0; seeking = false; vtime.Text = Clock(video.Position) + " / " + Clock(d); };
            seek.ValueChanged += (a, b) => { if (!seeking && video.NaturalDuration.HasTimeSpan) video.Position = TimeSpan.FromSeconds(seek.Value * video.NaturalDuration.TimeSpan.TotalSeconds); };
        }
        static string Clock(TimeSpan t) { return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }
        void Glyph() { ((TextBlock)playBtn.Content).Text = playing ? "\uE769" : "\uE768"; }
        void StartVideo(Photo p) { try { video.Source = new Uri(p.Path); video.Visibility = vbar.Visibility = Visibility.Visible; video.Play(); playing = true; Glyph(); } catch (Exception x) { Lib.Log(x); } }
        void StopVideo() { vtick.Stop(); if (video.Source != null) { video.Stop(); video.Close(); video.Source = null; } video.Visibility = vbar.Visibility = Visibility.Collapsed; Stage.Visibility = Visibility.Visible; playing = false; }
        void PlayPause() { if (video.Source == null) return; if (playing) video.Pause(); else video.Play(); playing = !playing; Glyph(); }

        // ---- side panel ------------------------------------------------------------------
        public void Mode(string m)
        {
            if (Stage.Cropping) EndCrop(false); bool wasEdit = mode == "edit"; if (wasEdit) Commit(); if (m == "edit" && mode != m && (Cur == null || Cur.Video)) return; mode = mode == m ? "" : m; session = null; side.Visibility = mode == "" ? Visibility.Collapsed : Visibility.Visible; Insets(); Chrome(true); if (mode == "info") BuildInfo(); if (mode == "edit") BuildEdit(); if (wasEdit && Cur != null) { Request(false); strip.InvalidateVisual(); } Focus();
        }
        static TextBlock Cap(string s) { var t = UI.Text(s, 12, true); t.Margin = new Thickness(0, 18, 0, 6); return t; }
        void BuildInfo()
        {
            var p = Cur; var s = new StackPanel { Margin = new Thickness(20, 18, 20, 20) }; side.Child = new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; s.Children.Add(new TextBlock { Text = "Info", FontFamily = T.Display, FontSize = 20, FontWeight = FontWeights.SemiBold });
            s.Children.Add(Cap("Caption")); var cap = new TextBox { Text = p.Caption, TextWrapping = TextWrapping.Wrap, MinHeight = 34 }; cap.LostFocus += (a, b) => { if (cap.Text.Trim() != p.Caption) { p.Caption = cap.Text.Trim(); Lib.Store(p); } }; s.Children.Add(cap);
            s.Children.Add(Cap("Tags, separated by commas")); var tags = new TextBox { Text = string.Join(", ", p.Tags) }; tags.LostFocus += (a, b) => { var n = tags.Text.Split(',').Select(x => x.Trim()).Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); if (!n.SequenceEqual(p.Tags)) { p.Tags = n; Lib.Store(p); } }; s.Children.Add(tags);
            var facts = new StackPanel(); s.Children.Add(facts); var hist = new System.Windows.Controls.Image { Height = 76, Stretch = Stretch.Fill, Margin = new Thickness(0, 6, 0, 0) }; s.Children.Add(Cap("Histogram")); s.Children.Add(hist);
            if (Stage.Bitmap != null && !p.Video) hist.Source = HistImage(Engine.Histogram(Stage.Bitmap));
            Action<string, string> fact = (k, v) => { if (string.IsNullOrWhiteSpace(v)) return; facts.Children.Add(Cap(k)); var t = UI.Text(v, 13, false); t.Margin = new Thickness(0, -3, 0, 0); facts.Children.Add(t); };
            Task.Run(() => p.Video || p.Cloud ? new ExifInfo() : Exif.Read(p.Path)).ContinueWith(t =>
            {
                if (Cur != p || mode != "info") return; var x = t.Result; fact("Taken", p.Date.ToString("dddd, d MMMM yyyy, HH:mm")); fact("File", p.Name + "\n" + Lib.Bytes(p.Size) + (x.W > 0 ? ",  " + x.W + " x " + x.H + ",  " + (x.W * (double)x.H / 1e6).ToString("0.0") + " MP" : "")); fact("Folder", p.Dir); fact("Camera", x.Camera); fact("Lens", x.Lens);
                var ex = new List<string>(); if (x.FNumber > 0) ex.Add("f/" + x.FNumber.ToString("0.#")); if (x.Exposure > 0) ex.Add(x.Exposure >= .4 ? x.Exposure.ToString("0.#") + " s" : "1/" + Math.Round(1 / x.Exposure) + " s"); if (x.Iso > 0) ex.Add("ISO " + x.Iso); if (x.Focal > 0) ex.Add(x.Focal.ToString("0.#") + " mm"); fact("Exposure", string.Join("   ", ex));
                if (x.Lat.HasValue && x.Lon.HasValue) { var c = System.Globalization.CultureInfo.InvariantCulture; string la = x.Lat.Value.ToString("0.00000", c), lo = x.Lon.Value.ToString("0.00000", c); fact("Place", la + ", " + lo); var b = UI.Btn("\uE707", "Open in maps", "Opens these coordinates on openstreetmap.org", () => UI.OpenUrl("https://www.openstreetmap.org/?mlat=" + la + "&mlon=" + lo + "#map=15/" + la + "/" + lo)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-10, 2, 0, 0); facts.Children.Add(b); }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        static ImageSource HistImage(int[][] h)
        {
            double mx = h.Max(c => c.Skip(2).Take(252).DefaultIfEmpty(1).Max()); var g = new DrawingGroup(); string[] col = { "#A0FF5A4F", "#A04FD67A", "#A04F94FF" }; using (var dc = g.Open())
            {
                dc.DrawRectangle(T.B("#262425"), null, new Rect(0, 0, 256, 80)); for (int c = 0; c < 3; c++) { var sg = new StreamGeometry(); using (var x = sg.Open()) { x.BeginFigure(new Point(0, 80), true, true); for (int i = 0; i < 256; i++) x.LineTo(new Point(i, 80 - Math.Min(78, 78 * Math.Sqrt(h[c][i] / Math.Max(1, mx)))), false, false); x.LineTo(new Point(255, 80), false, false); } dc.DrawGeometry(T.B(col[c]), null, sg); }
            }
            var im = new DrawingImage(g); im.Freeze(); return im;
        }
    }
}
