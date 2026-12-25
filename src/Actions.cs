using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shoebox
{
    static class Actions
    {
        public static void Recycle(Window w, List<Photo> ps) { Native.Recycle(new WindowInteropHelper(w).Handle, ps.Select(p => p.Path)); Lib.Remove(ps); }
        public static void Explore(Photo p) { try { Process.Start("explorer.exe", "/select,\"" + p.Path + "\""); } catch (Exception x) { Lib.Log(x); } }
        public static void OpenWith(Photo p) { try { Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + p.Path); } catch (Exception x) { Lib.Log(x); } }
        public static void Copy(List<Photo> ps, BitmapSource image)
        {
            try { var d = new DataObject(); var c = new StringCollection(); c.AddRange(ps.Select(p => p.Path).ToArray()); d.SetFileDropList(c); if (image != null) d.SetImage(image); Clipboard.SetDataObject(d, true); } catch (Exception x) { Lib.Log(x); }
        }
        public static void Print(Window w, Photo p)
        {
            var d = new PrintDialog(); var s = Decoder.Render(p, 4000, p.Edit); if (s == null) return; if (s.PixelWidth > s.PixelHeight && d.PrintTicket != null) d.PrintTicket.PageOrientation = System.Printing.PageOrientation.Landscape; if (d.ShowDialog() != true) return;
            double W = d.PrintableAreaWidth, H = d.PrintableAreaHeight, m = 24, k = Math.Min((W - 2 * m) / s.PixelWidth, (H - 2 * m) / s.PixelHeight); var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawImage(s, new Rect((W - s.PixelWidth * k) / 2, (H - s.PixelHeight * k) / 2, s.PixelWidth * k, s.PixelHeight * k)); d.PrintVisual(v, p.Name);
        }
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int b, string c, int d);
        public static void Wallpaper(Window w, Photo p) { try { var f = Path.Combine(Lib.DataDir, "wallpaper.jpg"); var s = Decoder.Render(p, 3840, p.Edit); if (s != null) { Decoder.Save(s, f, 94, null, false); SystemParametersInfo(20, 0, f, 3); } } catch (Exception x) { Lib.Log(x); } }

        public static string Unique(string path) { if (!File.Exists(path)) return path; string d = Path.GetDirectoryName(path), n = Path.GetFileNameWithoutExtension(path), e = Path.GetExtension(path); for (int i = 2; ; i++) { var q = Path.Combine(d, n + " (" + i + ")" + e); if (!File.Exists(q)) return q; } }
        static string Backup(Photo p) { return Path.Combine(p.Dir, ".originals", p.Name); }
        public static bool HasBackup(Photo p) { return File.Exists(Backup(p)); }
        public static bool CanOverwrite(Photo p) { return Formats.IsJpeg(p.Path) || p.Path.EndsWith(".png", StringComparison.OrdinalIgnoreCase); }
        static BitmapSource FullOf(Photo p) { var s = Decoder.Render(p, 0, p.Edit); if (s == null) throw new IOException("The picture could not be read."); return s; }
        public static string SaveCopy(Photo p) { bool png = p.Path.EndsWith(".png", StringComparison.OrdinalIgnoreCase); var f = Unique(Path.Combine(p.Dir, Path.GetFileNameWithoutExtension(p.Name) + " edited" + (png ? ".png" : ".jpg"))); Decoder.Save(FullOf(p), f, 95, p, true); return f; }
        public static void SaveOver(Photo p)
        {
            var s = FullOf(p); var b = Backup(p); if (!File.Exists(b)) { var d = Directory.CreateDirectory(Path.GetDirectoryName(b)); d.Attributes |= FileAttributes.Hidden; File.Copy(p.Path, b); }
            Decoder.Save(s, p.Path, 95, p, true); p.Edit = null; Reread(p);
        }
        public static void Restore(Photo p) { var b = Backup(p); File.Copy(b, p.Path, true); File.Delete(b); p.Edit = null; Reread(p); }
        static void Reread(Photo p) { var f = new FileInfo(p.Path); p.Size = f.Length; p.MTime = f.LastWriteTimeUtc.Ticks; p.Meta = false; p.Colors = 0; p.Touch(); Decoder.EnsureMeta(p); }

        /// <summary>Per-user registration. Windows still asks the user to confirm the default in Settings.</summary>
        public static void RegisterDefault()
        {
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location; var cu = Microsoft.Win32.Registry.CurrentUser;
            using (var k = cu.CreateSubKey(@"Software\Classes\Shoebox.Picture")) { k.SetValue("", "Picture"); using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", "\"" + exe + "\",0"); using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" \"%1\""); }
            using (var k = cu.CreateSubKey(@"Software\Shoebox\Capabilities")) { k.SetValue("ApplicationName", "Shoebox"); k.SetValue("ApplicationDescription", "Fast photo viewer and library"); using (var a = k.CreateSubKey("FileAssociations")) foreach (var e in Formats.Images) a.SetValue(e, "Shoebox.Picture"); }
            using (var k = cu.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("Shoebox", @"Software\Shoebox\Capabilities"); Native.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); UI.OpenUrl("ms-settings:defaultapps?registeredAppUser=Shoebox");
        }
        public static void Shortcut()
        {
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location; dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var d in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs }) { dynamic l = sh.CreateShortcut(Path.Combine(Environment.GetFolderPath(d), "Shoebox.lnk")); l.TargetPath = exe; l.WorkingDirectory = Path.GetDirectoryName(exe); l.Save(); }
        }
    }

    sealed class ExportDlg : Dlg
    {
        string size = "2048", fmt = "jpg", dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Shoebox Exports"); bool stop;
        public ExportDlg(Window o, List<Photo> ps) : base(o, ps.Count == 1 ? "Export a copy" : "Export " + ps.Count.ToString("N0") + " items", 480)
        {
            Label("Longest side, in pixels"); Body.Children.Add(UI.Choice(new[] { "0", "3840", "2048", "1280", "800" }, new[] { "Original", "3840", "2048", "1280", "800" }, size, v => size = v)); Label("Format"); Body.Children.Add(UI.Choice(new[] { "jpg", "png" }, new[] { "JPEG", "PNG" }, fmt, v => fmt = v));
            var ql = UI.Text("JPEG quality: 90", 12, true); ql.Margin = new Thickness(0, 14, 0, 4); Body.Children.Add(ql); var q = new Slider { Minimum = 50, Maximum = 100, Value = 90, Margin = new Thickness(-6, 0, -6, 0) }; q.ValueChanged += (a, b) => ql.Text = "JPEG quality: " + (int)q.Value; Body.Children.Add(q);
            var loc = new CheckBox { Content = "Remove location from the copies", IsChecked = true, Margin = new Thickness(0, 14, 0, 0) }; Body.Children.Add(loc); Label("Save to"); var dt = UI.Text(dir, 13, false); Body.Children.Add(dt); var ch = UI.Btn("\uE8B7", "Choose folder", null, () => { var d = Native.PickFolder(this, "Export to"); if (d != null) { dir = d; dt.Text = d; } }); ch.HorizontalAlignment = HorizontalAlignment.Left; ch.Margin = new Thickness(-10, 4, 0, 0); Body.Children.Add(ch); var st = UI.Text("", 12, true); st.Margin = new Thickness(0, 8, 0, 0); Body.Children.Add(st);
            Button go = null; go = UI.Primary("Export", () =>
            {
                go.IsEnabled = false; int box = int.Parse(size), ql2 = (int)q.Value, n = 0, bad = 0; bool strip = loc.IsChecked == true; string to = dir, ex = fmt;
                Task.Run(() =>
                {
                    Directory.CreateDirectory(to); foreach (var p in ps)
                    {
                        if (stop) break; try { if (p.Video) File.Copy(p.Path, Actions.Unique(Path.Combine(to, p.Name))); else { var s = Decoder.Render(p, box, p.Edit); if (s == null) throw new IOException("unreadable: " + p.Path); if (box > 0) s = Decoder.Shrink(s, box); Decoder.Save(s, Actions.Unique(Path.Combine(to, Path.GetFileNameWithoutExtension(p.Name) + "." + ex)), ql2, p, !strip); } } catch (Exception x) { bad++; Lib.Log(x); }
                        n++; Dispatcher.BeginInvoke(new Action(() => st.Text = "Exported " + n + " of " + ps.Count));
                    }
                }).ContinueWith(t => { if (t.IsFaulted) { st.Text = "Couldn't write to that folder. Choose another one."; go.IsEnabled = true; return; } if (stop) return; if (bad > 0) { st.Text = bad + " of " + ps.Count + " could not be exported. The rest are in the folder."; go.IsEnabled = true; } else { try { Process.Start("explorer.exe", "\"" + to + "\""); } catch { } Close(); } }, TaskScheduler.FromCurrentSynchronizationContext());
            }); Foot(UI.Btn(null, "Cancel", null, Close), go); Closed += (a, b) => stop = true;
        }
    }

    sealed class SettingsDlg : Dlg
    {
        public SettingsDlg(Window o) : base(o, "Settings", 540)
        {
            Label("Folders in your library"); var list = new StackPanel(); Body.Children.Add(list); Action fill = null; fill = () =>
            {
                list.Children.Clear(); foreach (var r in Lib.S.Roots.ToList()) { var root = r; var d = new DockPanel(); var x = UI.Btn("\uE711", null, "Stop watching. Files are not deleted.", () => { Lib.SetRoots(Lib.S.Roots.Where(q => q != root).ToList()); fill(); }); x.IsEnabled = Lib.S.Roots.Count > 1; DockPanel.SetDock(x, Dock.Right); d.Children.Add(x); var t = UI.Text(root, 13, false); t.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(t); list.Children.Add(d); }
            }; fill(); var add = UI.Btn("\uE710", "Add folder", null, () => { AddRoot(this); fill(); }); add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(-10, 2, 0, 0); Body.Children.Add(add);
            Label("Theme"); Body.Children.Add(UI.Choice(new[] { "system", "dark", "light" }, new[] { "Match Windows", "Dark", "Light" }, Lib.S.Theme, v => { Lib.S.Theme = v; Lib.Save(); T.Apply(); Native.Dress(this, T.Dark, false); Native.Dress(Owner, T.Dark, false); }));
            Label("Slideshow seconds per picture"); Body.Children.Add(UI.Choice(new[] { "2", "4", "7", "12" }, new[] { "2", "4", "7", "12" }, Lib.S.SlideSeconds.ToString(), v => { Lib.S.SlideSeconds = double.Parse(v); Lib.Save(); }));
            var kb = new CheckBox { Content = "Slowly pan and zoom during slideshows", IsChecked = Lib.S.KenBurns, Margin = new Thickness(0, 16, 0, 0) }; kb.Click += (a, b) => { Lib.S.KenBurns = kb.IsChecked == true; Lib.Save(); }; Body.Children.Add(kb);
            var bg = new CheckBox { Content = "Prepare all thumbnails in the background", IsChecked = Lib.S.Background, Margin = new Thickness(0, 12, 0, 0) }; bg.Click += (a, b) => { Lib.S.Background = bg.IsChecked == true; Lib.Save(); Thumbs.Want(2, Lib.S.Background ? (IList<Photo>)Lib.All : new Photo[0]); }; Body.Children.Add(bg);
            Label("Windows"); var row = new WrapPanel { Margin = new Thickness(-10, -4, 0, 0) }; row.Children.Add(UI.Btn("\uE8FB", "Make it the default viewer", "Registers Shoebox, then opens Windows Settings for you to confirm", () => { try { Actions.RegisterDefault(); } catch (Exception x) { Lib.Log(x); } })); Button sc = null; sc = UI.Btn("\uE8A7", "Add desktop and Start shortcuts", null, () => { try { Actions.Shortcut(); sc.IsEnabled = false; } catch (Exception x) { Lib.Log(x); } }); row.Children.Add(sc); Body.Children.Add(row);
            Label("Thumbnail cache"); Button cl = null; cl = UI.Btn("\uE74D", "Clear " + Lib.Bytes(Thumbs.DiskBytes), "Your photos are not affected", () => { Thumbs.Clear(); cl.IsEnabled = false; }); cl.HorizontalAlignment = HorizontalAlignment.Left; cl.Margin = new Thickness(-10, -4, 0, 0); Body.Children.Add(cl); Foot(UI.Primary("Done", Close));
        }
        public static void AddRoot(Window w)
        {
            var f = Native.PickFolder(w, "Add a folder to your library"); if (f != null) Add(f);
        }
        public static void Add(string f) { if (Lib.S.Roots.Any(r => (f.TrimEnd('\\') + "\\").StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) return; Lib.SetRoots(Lib.S.Roots.Where(r => !(r.TrimEnd('\\') + "\\").StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).Concat(new[] { f }).ToList()); }
    }

    sealed class Slideshow : Window
    {
        readonly List<Photo> items; public int Index; readonly System.Windows.Controls.Image[] im = { new System.Windows.Controls.Image(), new System.Windows.Controls.Image() }; int front; readonly DispatcherTimer t = new DispatcherTimer(); readonly Random rnd = new Random(); bool paused, closed; int token; readonly TextBlock note = new TextBlock { Foreground = Brushes.White, FontSize = 14, Margin = new Thickness(28), VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0 }; Dictionary<int, Task<BitmapSource>> ahead = new Dictionary<int, Task<BitmapSource>>(); Point? mouse;
        public Slideshow(IList<Photo> l, int start)
        {
            items = l.ToList(); Index = start; if (items.Any(p => !p.Video)) while (items[Index].Video) Index = (Index + 1) % items.Count; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowState = WindowState.Maximized; Topmost = true; Background = Brushes.Black; Cursor = Cursors.None; Title = "Slideshow"; FontFamily = T.Font; ShowInTaskbar = false;
            var g = new Grid { ClipToBounds = true }; foreach (var i in im) { i.Stretch = Stretch.Uniform; i.RenderTransformOrigin = new Point(.5, .5); i.Opacity = 0; g.Children.Add(i); } g.Children.Add(note); Content = g; t.Tick += (a, b) => Step(1); Loaded += (a, b) => Show(Index); Native.SetThreadExecutionState(0x80000003); Closed += (a, b) => { closed = true; t.Stop(); Native.SetThreadExecutionState(0x80000000); };
            MouseLeftButtonDown += (a, b) => Step(1); MouseRightButtonDown += (a, b) => Step(-1); MouseWheel += (a, b) => Step(b.Delta < 0 ? 1 : -1); MouseMove += (a, b) => { var p = b.GetPosition(this); if (mouse.HasValue && (p - mouse.Value).Length > 3) Note((Index + 1) + " of " + items.Count + "    Space pauses, Esc ends"); mouse = p; };
            KeyDown += (a, b) => { if (b.Key == Key.Escape || b.Key == Key.F5 || b.Key == Key.F11) Close(); else if (b.Key == Key.Right || b.Key == Key.Down || b.Key == Key.PageDown) Step(1); else if (b.Key == Key.Left || b.Key == Key.Up || b.Key == Key.PageUp) Step(-1); else if (b.Key == Key.S) { var p = items[Index]; p.Star = !p.Star; Lib.Store(p); Note(p.Star ? "Starred" : "Star removed"); } else if (b.Key == Key.Space) { paused = !paused; if (paused) t.Stop(); else t.Start(); Note(paused ? "Paused" : "Playing"); } };
        }
        void Note(string s) { note.Text = s; note.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(2.4)) { BeginTime = TimeSpan.Zero }); }
        void Step(int d) { int i = Index; for (int k = 0; k < items.Count; k++) { i = (i + d + items.Count) % items.Count; if (!items[i].Video) break; } Show(i); }
        Task<BitmapSource> Get(int i) { Task<BitmapSource> r; if (ahead.TryGetValue(i, out r)) return r; int box = (int)(Math.Max(ActualWidth, ActualHeight) * UI.Dpi(this) * (Lib.S.KenBurns ? 1.12 : 1)); var p = items[i]; return ahead[i] = Task.Run(() => { try { return Decoder.Render(p, box, p.Edit); } catch { return null; } }); }
        async void Show(int i)
        {
            t.Stop(); int me = ++token; Index = i; var b = await Get(i); if (closed || me != token) return; if (b == null && items.Count > 1 && ahead.Values.Any(x => x.IsCompleted && x.Result != null)) { Step(1); return; } int n = (i + 1) % items.Count; ahead = ahead.Where(k => k.Key == i || k.Key == n).ToDictionary(k => k.Key, k => k.Value); if (!items[n].Video) Get(n);
            front = 1 - front; var a = im[front]; var o = im[1 - front]; a.Source = b; Panel.SetZIndex(a, 1); Panel.SetZIndex(o, 0); double secs = Math.Max(1, Lib.S.SlideSeconds); bool move = Lib.S.KenBurns && SystemParameters.ClientAreaAnimation; var fade = new Duration(TimeSpan.FromMilliseconds(move ? 900 : 350));
            a.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, fade)); o.BeginAnimation(OpacityProperty, new DoubleAnimation(0, fade)); if (move)
            {
                var st = new ScaleTransform(1, 1); var tt = new TranslateTransform(); a.RenderTransform = new TransformGroup { Children = { st, tt } }; var d = new Duration(TimeSpan.FromSeconds(secs + 1.5)); bool zin = rnd.Next(2) == 0; double z = 1.09; st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(zin ? 1 : z, zin ? z : 1, d)); st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(zin ? 1 : z, zin ? z : 1, d)); tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, (rnd.NextDouble() - .5) * ActualWidth * .04, d)); tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, (rnd.NextDouble() - .5) * ActualHeight * .03, d));
            } else a.RenderTransform = null;
            t.Interval = TimeSpan.FromSeconds(secs); if (!paused && items.Count > 1) t.Start();
        }
    }

    sealed class CollageWin : Window
    {
        sealed class Cell { public int I; public Rect R; public double Angle; }
        readonly List<Photo> ps; readonly Dictionary<Photo, BitmapSource> pics = new Dictionary<Photo, BitmapSource>(); string style = "Mosaic", shape = "3:2", paper = "#FFFFFF"; double gap = .008; int seed = 1; readonly System.Windows.Controls.Image view = new System.Windows.Controls.Image { Stretch = Stretch.Uniform, Margin = new Thickness(28) };
        public CollageWin(Window o, List<Photo> l)
        {
            ps = l.Where(p => !p.Video).Take(80).ToList(); Owner = o; Title = "Collage"; Width = 1080; Height = 720; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontFamily = T.Font; FontSize = 13; SetResourceReference(BackgroundProperty, "Bg"); SetResourceReference(ForegroundProperty, "Text"); SourceInitialized += (a, b) => Native.Dress(this, T.Dark, false); KeyDown += (a, b) => { if (b.Key == Key.Escape) Close(); };
            var d = new DockPanel(); var s = new StackPanel { Width = 280, Margin = new Thickness(20) }; var bar = new Border { Child = s }; bar.SetResourceReference(Border.BackgroundProperty, "Panel"); DockPanel.SetDock(bar, Dock.Right); d.Children.Add(bar); d.Children.Add(view); Content = d; Action<string> cap = t => { var x = UI.Text(t, 12, true); x.Margin = new Thickness(0, 16, 0, 6); s.Children.Add(x); };
            s.Children.Add(new TextBlock { Text = "Collage", FontFamily = T.Display, FontSize = 20, FontWeight = FontWeights.SemiBold }); s.Children.Add(UI.Text(ps.Count + " pictures", 12.5, true)); cap("Layout"); s.Children.Add(UI.Choice(new[] { "Mosaic", "Grid", "Pile" }, new[] { "Mosaic", "Grid", "Picture pile" }, style, v => { style = v; Draw(); })); cap("Shape"); s.Children.Add(UI.Choice(new[] { "3:2", "1:1", "16:9", "4:5", "9:16" }, new[] { "3:2", "Square", "16:9", "4:5", "9:16" }, shape, v => { shape = v; Draw(); })); cap("Background"); s.Children.Add(UI.Choice(new[] { "#FFFFFF", "#141314", "#E9E2D6", "#24323A" }, new[] { "White", "Black", "Linen", "Slate" }, paper, v => { paper = v; Draw(); }));
            cap("Spacing"); var g = new Slider { Maximum = .03, Value = gap, Margin = new Thickness(-6, 0, -6, 0) }; g.ValueChanged += (a, b) => { gap = g.Value; Draw(); }; s.Children.Add(g); var sh = UI.Btn("\uE8B1", "Shuffle", null, () => { seed++; Draw(); }); sh.HorizontalAlignment = HorizontalAlignment.Left; sh.Margin = new Thickness(-10, 14, 0, 0); s.Children.Add(sh); var st = UI.Text("", 12, true); st.Margin = new Thickness(0, 10, 0, 0);
            Button sv = null; sv = UI.Primary("Save collage", () => { sv.IsEnabled = false; st.Text = "Saving..."; Save(f => { sv.IsEnabled = true; st.Text = f == null ? "Couldn't save the collage." : "Saved to " + f; if (f != null) Lib.Rescan(); }); }); sv.Margin = new Thickness(0, 18, 0, 0); s.Children.Add(sv); s.Children.Add(st);
            Task.Run(() => Parallel.ForEach(ps, new ParallelOptions { MaxDegreeOfParallelism = 6 }, p => { BitmapSource b = null; try { b = Decoder.Render(p, 700, p.Edit); } catch { } if (b != null) lock (pics) pics[p] = b; })).ContinueWith(t => Draw(), TaskScheduler.FromCurrentSynchronizationContext());
        }
        double Ratio() { var q = shape.Split(':'); return double.Parse(q[0]) / double.Parse(q[1]); }
        List<Cell> Layout(double W, double H)
        {
            var r = new Random(seed); var ord = Enumerable.Range(0, ps.Count).ToList(); if (seed > 1) ord = ord.OrderBy(i => r.Next()).ToList(); var o = new List<Cell>(); double g = gap * Math.Max(W, H); int n = ord.Count; if (n == 0) return o;
            if (style == "Grid") { int c = Math.Max(1, (int)Math.Round(Math.Sqrt(n * W / H))), rows = (n + c - 1) / c; double h = (H - g * (rows + 1)) / rows; for (int k = 0; k < n; k++) { int row = k / c, inRow = row == rows - 1 ? n - row * c : c; double w = (W - g * (inRow + 1)) / inRow; o.Add(new Cell { I = ord[k], R = new Rect(g + (k % c) * (w + g), g + row * (h + g), w, h) }); } }
            else if (style == "Mosaic")
            {
                var a = ord.Select(i => Math.Max(.5, Math.Min(2.4, ps[i].Aspect))).ToList(); double sum = a.Sum(); int rows = Math.Max(1, Math.Min(n, (int)Math.Round(Math.Sqrt(sum * H / W)))); var lines = new List<List<int>>(); int k = 0; double used = 0; for (int q = 0; q < rows; q++) { var line = new List<int>(); double goal = sum * (q + 1) / rows; while (k < n && (line.Count == 0 || (used + a[k] / 2 <= goal && n - k > rows - q - 1))) { used += a[k]; line.Add(k++); } if (q == rows - 1) while (k < n) line.Add(k++); if (line.Count > 0) lines.Add(line); }
                var hs = lines.Select(l => (W - g * (l.Count + 1)) / l.Sum(i => a[i])).ToList(); double f = (H - g * (lines.Count + 1)) / hs.Sum(), y = g; for (int q = 0; q < lines.Count; q++) { double x = g; foreach (int i in lines[q]) { double w = a[i] * hs[q]; o.Add(new Cell { I = ord[i], R = new Rect(x, y, w, hs[q] * f) }); x += w + g; } y += hs[q] * f + g; }
            }
            else { int c = Math.Max(1, (int)Math.Round(Math.Sqrt(n * W / H))), rows = (n + c - 1) / c; double sz = Math.Min(W / c, H / rows) * 1.22; if (n == 1) sz = Math.Min(W, H) * .75; foreach (int k in Enumerable.Range(0, n).OrderBy(z => r.Next())) { double asp = ps[ord[k]].Aspect, w = asp > 1 ? sz : sz * asp, h = asp > 1 ? sz / asp : sz, cx = (k % c + .5 + (r.NextDouble() - .5) * .3) * W / c, cy = (k / c + .5 + (r.NextDouble() - .5) * .3) * H / rows; cx = Math.Max(w * .45, Math.Min(W - w * .45, cx)); cy = Math.Max(h * .45, Math.Min(H - h * .45, cy)); o.Add(new Cell { I = ord[k], R = new Rect(cx - w / 2, cy - h / 2, w, h), Angle = (r.NextDouble() - .5) * 26 }); } }
            return o;
        }
        void Paint(DrawingContext dc, double W, double H, Func<int, BitmapSource> get)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H))); dc.DrawRectangle(T.B(paper), null, new Rect(0, 0, W, H)); foreach (var c in Layout(W, H))
            {
                var b = get(c.I); if (b == null) continue; var r = c.R; if (style == "Pile") { dc.PushTransform(new RotateTransform(c.Angle, r.X + r.Width / 2, r.Y + r.Height / 2)); double e = Math.Max(W, H) * .008; for (int k = 3; k > 0; k--) dc.DrawRectangle(T.B("#22000000"), null, new Rect(r.X - e + k * e * .25, r.Y - e + k * e * .35, r.Width + 2 * e, r.Height + 2 * e)); dc.DrawRectangle(Brushes.White, null, new Rect(r.X - e, r.Y - e, r.Width + 2 * e, r.Height + 2 * e)); }
                dc.PushClip(new RectangleGeometry(r)); double q = Math.Max(r.Width / b.PixelWidth, r.Height / b.PixelHeight), w = b.PixelWidth * q, h = b.PixelHeight * q; dc.DrawImage(b, new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h)); dc.Pop(); if (style == "Pile") dc.Pop();
            } dc.Pop();
        }
        void Draw() { double k = Ratio(), W = k >= 1 ? 1200 : 1200 * k, H = k >= 1 ? 1200 / k : 1200; var g = new DrawingGroup(); RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.HighQuality); using (var dc = g.Open()) Paint(dc, W, H, i => { lock (pics) { BitmapSource b; return pics.TryGetValue(ps[i], out b) ? b : null; } }); view.Source = new DrawingImage(g); }
        public void Save(Action<string> done)
        {
            double k = Ratio(), W = k >= 1 ? 4200 : 4200 * k, H = k >= 1 ? 4200 / k : 4200; var th = new Thread(() =>
            {
                string f = null; try { var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); int box = ps.Count > 30 ? 1000 : ps.Count > 9 ? 1600 : 3000; using (var dc = v.RenderOpen()) Paint(dc, W, H, i => Decoder.Render(ps[i], box, ps[i].Edit)); var rt = new RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32); rt.Render(v); var dir = Path.Combine(Environment.GetEnvironmentVariable("SHOEBOX_OUT") ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Shoebox Collages"); Directory.CreateDirectory(dir); f = Actions.Unique(Path.Combine(dir, "Collage " + DateTime.Now.ToString("yyyy-MM-dd") + ".jpg")); Decoder.Save(Decoder.Flatten(rt, true), f, 93, null, false); } catch (Exception x) { f = null; Lib.Log(x); }
                Dispatcher.BeginInvoke(new Action(() => done(f)));
            }); th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start();
        }
    }
}
