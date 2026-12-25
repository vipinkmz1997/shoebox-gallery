using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Shoebox
{
    public sealed class SideItem
    {
        public string Text { get; set; } public string Glyph { get; set; } public string Count { get; set; } public double Height { get; set; } public double Size { get; set; } public FontWeight Weight { get; set; } public Thickness Pad { get; set; } public VerticalAlignment VAlign { get; set; } public Visibility GlyphVis { get; set; } public bool Enabled { get; set; }
        public string Kind; public object Tag; public override string ToString() { return Text; }
        public static SideItem Head(string t, bool big) { return new SideItem { Text = t, Height = big ? 40 : 28, Size = big ? 15 : 12.5, Weight = FontWeights.SemiBold, Pad = new Thickness(12, 0, 0, 5), VAlign = VerticalAlignment.Bottom, GlyphVis = Visibility.Collapsed, Kind = "head" }; }
        public static SideItem Of(string kind, string g, string t, int n, object tag) { return new SideItem { Text = t, Glyph = g, Count = n > 0 ? n.ToString("N0") : "", Height = 32, Size = 13, Weight = FontWeights.Normal, VAlign = VerticalAlignment.Center, Enabled = true, Kind = kind, Tag = tag }; }
    }

    static class Chrome
    {
        /// <summary>Removes the system title bar but keeps snapping, resizing and shadows.</summary>
        public static void Setup(Window w, FrameworkElement root, bool acrylic)
        {
            WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = acrylic ? new Thickness(-1) : new Thickness(1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            w.SourceInitialized += (a, b) => Native.Dress(w, T.Dark || acrylic, acrylic); Action fit = () => { bool m = w.WindowState == WindowState.Maximized && w.ResizeMode != ResizeMode.NoResize; root.Margin = m ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + SystemParameters.FixedFrameVerticalBorderWidth + 1) : new Thickness(0); }; w.StateChanged += (a, b) => fit(); w.Loaded += (a, b) => fit();
        }
        public static StackPanel Buttons(Window w)
        {
            var max = UI.Btn("\uE922", null, "Maximize", () => w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized); w.StateChanged += (a, b) => ((TextBlock)max.Content).Text = w.WindowState == WindowState.Maximized ? "\uE923" : "\uE922"; var r = UI.Row(UI.Btn("\uE921", null, "Minimize", () => w.WindowState = WindowState.Minimized), max, UI.Btn("\uE8BB", null, "Close", w.Close)); foreach (Button b in r.Children) ((TextBlock)b.Content).FontSize = 11; return r;
        }
    }

    sealed class QuickWindow : Window
    {
        public readonly Viewer View;
        public QuickWindow(string file)
        {
            Title = Path.GetFileName(file); FontFamily = T.Font; FontSize = 13; UseLayoutRounding = true; Width = 1200; Height = 800; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Native.HasBackdrop ? Brushes.Transparent : T.B("#0E0D0E"); View = new Viewer(this, true); Content = View; Shoebox.Chrome.Setup(this, View, Native.HasBackdrop); if (Program.Placement == null) WindowState = WindowState.Maximized;
            var p = Lib.Find(file); View.Closed += q => Close(); View.ShowInLibrary += q => { Program.ShowLibrary(q.Path); Close(); }; Closed += (a, b) => View.Dispose(); Loaded += (a, b) => { View.Open(new[] { p }, p, null); Task.Run(() => Lib.Siblings(file)).ContinueWith(t => { if (!t.IsFaulted) View.SetSiblings(t.Result); }, TaskScheduler.FromCurrentSynchronizationContext()); };
        }
    }

    sealed class MainWindow : Window
    {
        public readonly PhotoGrid Grid = new PhotoGrid(); public readonly Viewer View; readonly ListBox side = new ListBox(); readonly TextBox search = new TextBox { Width = 400, Height = 34, Padding = new Thickness(32, 0, 28, 0), ToolTip = "Search (Ctrl+F)" }; readonly TextBlock hint = new TextBlock { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(35, 0, 0, 0), Text = "Search names, folders, dates, tags or color:blue" };
        readonly TextBlock status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; readonly StackPanel tools = new StackPanel { Orientation = Orientation.Horizontal }; readonly Slider size = new Slider { Minimum = 80, Maximum = 340, Width = 130, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Thumbnail size (Ctrl+wheel)" }; readonly DispatcherTimer typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) }, sync = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) }; readonly ContentControl groupHost = new ContentControl { Focusable = false };
        public readonly List<Photo> Held = new List<Photo>(); string view = "all"; Album album; bool quiet; double cost; DateTime last; List<Section> dups; List<Photo> bgFor; Button holdBtn; string pendingReveal;

        public MainWindow()
        {
            Title = "Shoebox"; Width = 1360; Height = 860; MinWidth = 820; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = T.Font; FontSize = 13; UseLayoutRounding = true; AllowDrop = true; SetResourceReference(BackgroundProperty, "Bg"); SetResourceReference(ForegroundProperty, "Text"); if (Program.Placement == null) WindowState = WindowState.Maximized;
            var root = new Grid(); var d = new DockPanel(); root.Children.Add(d); Content = root; Shoebox.Chrome.Setup(this, root, false); var bar = TopBar(); DockPanel.SetDock(bar, Dock.Top); d.Children.Add(bar); var tray = Tray(); DockPanel.SetDock(tray, Dock.Bottom); d.Children.Add(tray);
            var sb = new Border { Width = 248, Child = side, Padding = new Thickness(0, 0, 0, 6) }; sb.SetResourceReference(Border.BackgroundProperty, "Panel"); DockPanel.SetDock(sb, Dock.Left); d.Children.Add(sb); d.Children.Add(Grid); side.ItemTemplate = (DataTemplate)Application.Current.FindResource("Side"); side.SelectionChanged += (a, b) => { if (!quiet) Pick(side.SelectedItem as SideItem); }; side.MouseRightButtonUp += SideMenu; side.Drop += SideDrop; side.AllowDrop = true;
            View = new Viewer(this, false) { Visibility = Visibility.Collapsed }; root.Children.Add(View); View.Closed += p => { d.Visibility = Visibility.Visible; if (p != null) Grid.Reveal(p, true); Grid.Focus(); if (stale) Refresh(); };
            Grid.RowH = Lib.S.ThumbHeight; size.Value = Lib.S.ThumbHeight; size.ValueChanged += (a, b) => { Grid.SetRowHeight(size.Value); Lib.S.ThumbHeight = size.Value; Lib.Save(); }; Grid.ZoomBy += k => size.Value *= k; Grid.SelectionChanged += TrayUpdate; Grid.Open += (p, r) => OpenPhoto(p, r); Grid.PlaySection += s => Play(s.Items, 0); Grid.MouseRightButtonUp += (a, b) => { if (Selection().Count > 0) PhotoMenu(null); };
            Grid.ViewMoved += () => { if (!sync.IsEnabled) sync.Start(); }; sync.Tick += (a, b) => { sync.Stop(); SyncSide(); }; typing.Tick += (a, b) => { typing.Stop(); dups = view == "dups" ? dups : null; Rebuild(false); }; search.TextChanged += (a, b) => { hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Hidden; typing.Stop(); typing.Start(); };
            Lib.Changed += OnLib; Lib.Progress += TrayUpdate; Closed += (a, b) => { Lib.Changed -= OnLib; Lib.Progress -= TrayUpdate; View.Dispose(); }; DragOver += (a, b) => { b.Effects = b.Data.GetDataPresent("ShoeboxPhotos") ? DragDropEffects.None : DragDropEffects.Copy; b.Handled = true; }; Drop += OnDrop; Loaded += (a, b) => { Grid.Focus(); Refresh(); };
            Grid.EmptyTitle = "Looking for photos"; Grid.EmptyText = "Reading the folders in your library.";
        }

        // ---- chrome -----------------------------------------------------------------
        FrameworkElement TopBar()
        {
            var g = new Grid { Height = 52 }; g.SetResourceReference(Panel.BackgroundProperty, "Panel"); g.MouseLeftButtonDown += (a, b) => { if (b.ClickCount == 2) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; else try { DragMove(); } catch { } };
            var name = new TextBlock { Text = "Shoebox", FontFamily = T.Display, FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 1) }; var mark = new System.Windows.Controls.Image { Source = Program.Logo(), Width = 24, Height = 24 }; RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality); var l = UI.Row(mark, name); l.Margin = new Thickness(18, 0, 0, 0); l.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(l);
            var box = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(search, "Search"); box.Children.Add(search); hint.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); box.Children.Add(hint); var i = UI.Icon("\uE721", 14); i.HorizontalAlignment = HorizontalAlignment.Left; i.Margin = new Thickness(12, 0, 0, 0); i.IsHitTestVisible = false; i.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); box.Children.Add(i); g.Children.Add(box); SearchHelp(box);
            GroupPick(); var r = UI.Row(groupHost, new Border { Width = 10 }, UI.Btn("\uE713", null, "Settings", () => new SettingsDlg(this).ShowDialog()), new Border { Width = 10 }, Shoebox.Chrome.Buttons(this)); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 0, 8, 0); r.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(r); return g;
        }
        void GroupPick() { groupHost.Content = UI.Choice(new[] { "folder", "month", "day" }, new[] { "Folders", "Months", "Days" }, Lib.S.Group, v => { Lib.S.Group = v; Lib.Save(); if (view == "dups") view = "all"; Rebuild(false); SyncSide(); }); }
        void SearchHelp(UIElement at)
        {
            var hex = new[] { "#E5484D", "#F2803A", "#F0C32E", "#46A758", "#2BB5A5", "#3B82F6", "#8E5FE0", "#E66BA8", "#1B1B1B", "#F5F5F5", "#8A8A8A", "#8B5E3C" }; var s = new StackPanel { Margin = new Thickness(14, 12, 14, 12) }; s.Children.Add(UI.Text("By color", 12, true)); var row = new WrapPanel { Margin = new Thickness(-3, 7, 0, 8), Width = 372 }; s.Children.Add(row); var pop = new Popup { PlacementTarget = at, Placement = PlacementMode.Bottom, VerticalOffset = 6, AllowsTransparency = true, StaysOpen = true }; Action<string> put = q => { search.Text = string.Join(" ", search.Text.Split(' ').Where(w => w != "" && !(q.StartsWith("color:") && w.StartsWith("color:")) && w != q).Concat(new[] { q })); search.CaretIndex = search.Text.Length; };
            for (int i = 0; i < hex.Length; i++) { var c = Search.Colors[i]; var b = UI.Btn(null, c, c, () => put("color:" + c)); b.Focusable = false; b.Width = b.Height = 28; b.Padding = new Thickness(0); b.Margin = new Thickness(0, 0, 3, 0); var e = new System.Windows.Shapes.Ellipse { Width = 20, Height = 20, Fill = T.B(hex[i]), StrokeThickness = 1 }; e.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Dim"); b.Content = e; row.Children.Add(b); }
            var f = UI.Row(); foreach (var k in new[] { "is:star|Starred", "is:video|Videos", "is:photo|Photos", "is:edited|Edited" }) { var q = k.Split('|'); var b = UI.Btn(null, q[1], null, () => put(q[0])); b.Focusable = false; b.Height = 28; b.Margin = new Thickness(0, 0, 6, 0); b.SetResourceReference(Control.BackgroundProperty, "Line"); f.Children.Add(b); } s.Children.Add(f); var o = new Border { Child = s, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) }; o.SetResourceReference(Border.BackgroundProperty, "Raised"); o.SetResourceReference(Border.BorderBrushProperty, "Line"); pop.Child = o;
            search.GotKeyboardFocus += (a, b) => pop.IsOpen = true; search.LostKeyboardFocus += (a, b) => pop.IsOpen = false; LocationChanged += (a, b) => pop.IsOpen = false; Deactivated += (a, b) => pop.IsOpen = false;
        }
        FrameworkElement Tray()
        {
            var g = new Grid { Height = 54 }; g.SetResourceReference(Panel.BackgroundProperty, "Panel"); foreach (var w in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star) }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w }); status.Margin = new Thickness(20, 0, 12, 0); g.Children.Add(status);
            holdBtn = UI.Btn("\uE718", "Hold", "Keep these pictures in the tray while you look in other folders", Hold); Button alb = null; alb = UI.Btn("\uE93C", "Add to album", null, () => AlbumMenu(alb)); foreach (var b in new[] { holdBtn, alb, UI.Btn("\uE734", null, "Star (S)", Star), UI.Btn("\uE7AD", null, "Rotate (R)", () => Rotate(1)), UI.Btn("\uE786", "Slideshow", null, () => Play(Selection(), 0)), UI.Btn("\uE80A", "Collage", null, Collage), UI.Btn("\uEDE1", "Export", null, Export), UI.Btn("\uE74D", null, "Move to Recycle Bin (Del)", Delete) }) { b.Margin = new Thickness(1, 0, 1, 0); tools.Children.Add(b); }
            tools.VerticalAlignment = VerticalAlignment.Center; System.Windows.Controls.Grid.SetColumn(tools, 1); g.Children.Add(tools); var small = UI.Icon("\uE8B9", 12); var large = UI.Icon("\uE8B9", 18); small.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); large.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); var z = UI.Row(small, size, large); size.Margin = new Thickness(6, 0, 6, 0); z.HorizontalAlignment = HorizontalAlignment.Right; z.Margin = new Thickness(0, 0, 20, 0); System.Windows.Controls.Grid.SetColumn(z, 2); g.Children.Add(z); TrayUpdate(); return g;
        }
        void TrayUpdate()
        {
            int n = Grid.Selected.Count, h = Held.Count; tools.Visibility = n + h > 0 ? Visibility.Visible : Visibility.Hidden; if (holdBtn != null) { var t = (TextBlock)((StackPanel)holdBtn.Content).Children[1]; t.Text = h > 0 && n == 0 ? "Release" : "Hold"; }
            if (n + h > 0) status.Text = (n > 0 ? n.ToString("N0") + " selected" : "") + (h > 0 ? (n > 0 ? " + " : "") + h.ToString("N0") + " held" : ""); else if (Lib.Scanning && Lib.ToRead > 0) status.Text = "Reading " + Lib.Read.ToString("N0") + " of " + Lib.ToRead.ToString("N0") + " files"; else if (Lib.Scanning) status.Text = "Checking folders"; else { int k = Thumbs.Pending; status.Text = Grid.Photos.Count.ToString("N0") + " items" + (k > 0 && Lib.S.Background ? "   Preparing thumbnails, " + k.ToString("N0") + " left" : ""); }
        }

        // ---- data to screen ------------------------------------------------------------
        bool stale; void OnLib() { if (View.Visibility == Visibility.Visible) { stale = true; return; } if (Lib.Scanning && (DateTime.Now - last).TotalSeconds < cost * 12) { stale = true; return; } Refresh(); }
        public void Refresh()
        {
            stale = false; var w = Stopwatch.StartNew(); Sidebar(); Rebuild(true); cost = w.Elapsed.TotalSeconds; last = DateTime.Now; TrayUpdate(); if (Lib.S.Background && !Lib.Scanning && bgFor != Lib.All) { bgFor = Lib.All; Thumbs.Want(2, bgFor.OrderByDescending(p => p.Taken).ToList()); }
            if (pendingReveal != null) { Photo p; if (Lib.ByPath.TryGetValue(pendingReveal, out p)) { pendingReveal = null; Grid.Reveal(p, true); } }
        }
        void Rebuild(bool keep)
        {
            string q = search.Text.Trim(); if (view == "dups") { Grid.EmptyTitle = dups == null ? "Comparing files" : "No duplicates"; Grid.EmptyText = dups == null ? "Only files of the same size are read." : "Every file in your library is unique."; Grid.Show(dups == null ? new List<Section>() : dups.Select(s => new Section { Title = s.Title, Sub = s.Sub, Key = "", Items = s.Items.Where(p => Lib.ByPath.ContainsKey(p.Path)).ToList() }).Where(s => s.Items.Count > 1).ToList(), keep); return; }
            var l = Lib.Build(view, album, q); if (l.Count == 0) { bool busy = Lib.Scanning && Lib.All.Count == 0; Grid.EmptyTitle = busy ? "Looking for photos" : q != "" ? "Nothing matches \"" + q + "\"" : view == "star" ? "No starred photos yet" : view == "album" ? "This album is empty" : view == "edited" ? "No edited photos yet" : view == "video" ? "No videos here" : "No photos in these folders"; Grid.EmptyText = busy ? "Reading the folders in your library." : q != "" ? "Try a folder name, a month, a camera, or color:green." : view == "star" ? "Press S on a photo, or click the star on its corner." : view == "album" ? "Drag photos onto it from any folder." : view == "edited" ? "Open a photo and press E." : "Drop a folder here, or add one in Settings."; } Grid.Show(l, keep); TrayUpdate();
        }
        void Sidebar()
        {
            var l = new List<SideItem>(); var all = Lib.All; l.Add(SideItem.Head("Library", true)); l.Add(SideItem.Of("all", "\uE8B9", "All photos", all.Count, null)); l.Add(SideItem.Of("star", "\uE734", "Starred", all.Count(p => p.Star), null)); l.Add(SideItem.Of("recent", "\uE823", "Recent", 0, null)); l.Add(SideItem.Of("video", "\uE714", "Videos", all.Count(p => p.Video), null)); l.Add(SideItem.Of("edited", "\uE70F", "Edited", all.Count(p => p.Edit != null), null)); l.Add(SideItem.Of("dups", "\uE8C8", "Duplicates", 0, null)); l.Add(SideItem.Head("Albums", true)); foreach (var a in Lib.S.Albums.OrderBy(a => a.Name)) l.Add(SideItem.Of("album", "\uE93C", a.Name, a.Paths.Count, a)); l.Add(SideItem.Of("newalbum", "\uE710", "New album", 0, null)); l.Add(SideItem.Head("Folders", true));
            int yr = 0; foreach (var f in Lib.Folders) { if (f.Date.Year != yr) { yr = f.Date.Year; l.Add(SideItem.Head(yr.ToString(), false)); } l.Add(SideItem.Of("folder", "\uE8B7", f.Name, f.Count, f)); } l.Add(SideItem.Of("addfolder", "\uE710", "Add folder", 0, null)); quiet = true; side.ItemsSource = l; quiet = false; SyncSide();
        }
        void SyncSide()
        {
            var l = side.ItemsSource as List<SideItem>; if (l == null) return; string key = view == "all" && Lib.S.Group == "folder" && search.Text == "" && Grid.Photos.Count > 0 ? Grid.TopKey : null; var it = view == "album" ? l.FirstOrDefault(i => i.Tag == album && album != null) : key != null && !atTop() ? l.FirstOrDefault(i => i.Kind == "folder" && ((Folder)i.Tag).Path.Equals(key, StringComparison.OrdinalIgnoreCase)) : l.FirstOrDefault(i => i.Kind == view); if (it == null || it == side.SelectedItem) return; quiet = true; side.SelectedItem = it; if (!side.IsMouseOver) side.ScrollIntoView(it); quiet = false;
        }
        bool atTop() { return Grid.AtTop && !(side.SelectedItem is SideItem && ((SideItem)side.SelectedItem).Kind == "folder"); }
        void Pick(SideItem i)
        {
            if (i == null) return; switch (i.Kind)
            {
                case "folder": if (view != "all" || Lib.S.Group != "folder" || search.Text != "") { view = "all"; album = null; Lib.S.Group = "folder"; GroupPick(); search.Text = ""; typing.Stop(); Rebuild(false); } Grid.ScrollToSection(((Folder)i.Tag).Path); break;
                case "newalbum": NewAlbum(new List<Photo>()); break; case "addfolder": SettingsDlg.AddRoot(this); SyncSide(); break; case "album": view = "album"; album = (Album)i.Tag; Rebuild(false); break;
                case "dups": view = "dups"; dups = null; Rebuild(false); Task.Run(() => Lib.Duplicates((a, b) => Dispatcher.BeginInvoke(new Action(() => { if (view == "dups") status.Text = "Compared " + a.ToString("N0") + " of " + b.ToString("N0"); })))).ContinueWith(t => { dups = t.IsFaulted ? new List<Section>() : t.Result; if (view == "dups") Rebuild(false); TrayUpdate(); }, TaskScheduler.FromCurrentSynchronizationContext()); break;
                default: view = i.Kind; album = null; Rebuild(false); break;
            }
        }
        public void Go(string v) { view = v; Rebuild(false); SyncSide(); } public void Find(string q) { search.Text = q; typing.Stop(); Rebuild(false); }
        public void Reveal(string path) { pendingReveal = path; view = "all"; search.Text = ""; if (IsLoaded) Refresh(); }

        // ---- commands ---------------------------------------------------------------------
        public List<Photo> Selection() { var s = new HashSet<Photo>(Held); return Held.Concat(Grid.Photos.Where(p => Grid.Selected.Contains(p) && s.Add(p))).ToList(); }
        public void OpenPhoto(Photo p, Rect r) { var at = Grid.TranslatePoint(new Point(r.X, r.Y), View.Parent as UIElement); View.Open(Grid.Photos, p, new Rect(at, r.Size)); }
        void Hold() { if (Grid.Selected.Count == 0) Held.Clear(); else { foreach (var p in Grid.Photos) if (Grid.Selected.Contains(p) && !Held.Contains(p)) Held.Add(p); Grid.ClearSelection(); } TrayUpdate(); }
        void Star() { var s = Selection(); if (s.Count == 0) return; bool on = !s.All(p => p.Star); foreach (var p in s) { p.Star = on; Lib.Store(p); } Sidebar(); Grid.Redraw(); }
        void Rotate(int q) { foreach (var p in Selection().Where(p => !p.Video)) { var e = p.Edit ?? new Edit(); e.Rotate(q); p.Edit = e; Lib.Store(p); } Rebuild(true); }
        void Play(IList<Photo> l, int at) { if (l.Count == 0) l = Grid.Photos; if (l.All(p => p.Video)) return; var s = new Slideshow(l, at); s.Closed += (a, b) => { Activate(); Grid.Focus(); Grid.Redraw(); }; s.Show(); }
        void Collage() { var s = Selection(); if (s.Any(p => !p.Video)) new CollageWin(this, s).ShowDialog(); } void Export() { var s = Selection(); if (s.Count > 0) new ExportDlg(this, s).ShowDialog(); }
        void Delete()
        {
            var s = Grid.Photos.Where(Grid.Selected.Contains).ToList(); if (s.Count == 0) return; if (!Dlg.Ask(this, "Move " + (s.Count == 1 ? "1 item" : s.Count.ToString("N0") + " items") + " to the Recycle Bin?", (s.Count == 1 ? s[0].Name + " will be removed from its folder." : "They will be removed from their folders.") + " You can restore from the Recycle Bin.", "Move to Recycle Bin")) return; Actions.Recycle(this, s); Held.RemoveAll(p => !File.Exists(p.Path));
        }
        void NewAlbum(List<Photo> with) { var n = Dlg.Prompt(this, "New album", "", "Create"); if (n != null) { var a = new Album { Name = n }; Lib.S.Albums.Add(a); Lib.AddTo(a, with); if (with.Count == 0) { view = "album"; album = a; Rebuild(false); } } Sidebar(); }
        void AlbumItems(ItemsControl m) { var s = Selection(); foreach (var x in Lib.S.Albums.OrderBy(a => a.Name)) { var a = x; m.Items.Add(UI.Item(a.Name, null, () => { Lib.AddTo(a, s); Sidebar(); })); } m.Items.Add(UI.Item("New album...", null, () => NewAlbum(s))); }
        void AlbumMenu(UIElement at) { var m = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Top }; AlbumItems(m); m.IsOpen = true; }
        void PhotoMenu(UIElement at)
        {
            var s = Selection(); var one = Grid.Current; var m = new ContextMenu(); m.Items.Add(UI.Item("Open", "Enter", () => { if (one != null) OpenPhoto(one, Grid.RectOf(one)); })); m.Items.Add(UI.Item(s.All(p => p.Star) ? "Remove star" : "Star", "S", Star)); m.Items.Add(UI.Item("Rotate right", "R", () => Rotate(1))); m.Items.Add(UI.Item("Rotate left", "Shift+R", () => Rotate(-1))); m.Items.Add(new Separator()); var al = new MenuItem { Header = "Add to album" }; AlbumItems(al); m.Items.Add(al);
            if (view == "album" && album != null) { var a = album; m.Items.Add(UI.Item("Remove from this album", null, () => { a.Paths.RemoveAll(x => s.Any(p => p.Path.Equals(x, StringComparison.OrdinalIgnoreCase))); Lib.Save(); Sidebar(); Rebuild(true); })); } m.Items.Add(UI.Item("Tag...", "T", Tag2)); m.Items.Add(new Separator()); m.Items.Add(UI.Item("Copy", "Ctrl+C", () => Actions.Copy(s, null))); m.Items.Add(UI.Item("Export...", "Ctrl+E", Export)); m.Items.Add(UI.Item("Collage...", null, Collage)); if (one != null) m.Items.Add(UI.Item("Show in Explorer", null, () => Actions.Explore(one))); m.Items.Add(new Separator()); m.Items.Add(UI.Item("Move to Recycle Bin", "Del", Delete)); m.IsOpen = true;
        }
        void Tag2() { var s = Selection(); if (s.Count == 0) return; var t = Dlg.Prompt(this, "Add tags, separated by commas", "", "Add"); if (t == null) return; foreach (var p in s) { p.Tags = p.Tags.Concat(t.Split(',').Select(x => x.Trim()).Where(x => x != "")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(); Lib.Store(p); } }
        SideItem ItemAt(DependencyObject o) { while (o != null && !(o is ListBoxItem)) o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); return o == null ? null : ((ListBoxItem)o).DataContext as SideItem; }
        void SideMenu(object o, MouseButtonEventArgs e)
        {
            var i = ItemAt(e.OriginalSource as DependencyObject); if (i == null) return; var m = new ContextMenu(); if (i.Kind == "album") { var a = (Album)i.Tag; m.Items.Add(UI.Item("Rename...", null, () => { var n = Dlg.Prompt(this, "Rename album", a.Name, "Rename"); if (n != null) { a.Name = n; Lib.Save(); Sidebar(); Rebuild(true); } })); m.Items.Add(UI.Item("Delete album", null, () => { if (Dlg.Ask(this, "Delete this album?", "The photos in it stay where they are.", "Delete album")) { Lib.S.Albums.Remove(a); Lib.Save(); view = "all"; album = null; Sidebar(); Rebuild(false); } })); }
            else if (i.Kind == "folder") { var f = (Folder)i.Tag; m.Items.Add(UI.Item("Slideshow", null, () => Play(Lib.All.Where(p => p.Dir.Equals(f.Path, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Date).ToList(), 0))); m.Items.Add(UI.Item("Open in Explorer", null, () => { try { Process.Start("explorer.exe", "\"" + f.Path + "\""); } catch { } })); } else return; e.Handled = true; m.IsOpen = true;
        }
        void SideDrop(object o, DragEventArgs e) { var i = ItemAt(e.OriginalSource as DependencyObject); if (i == null || !e.Data.GetDataPresent("ShoeboxPhotos")) return; e.Handled = true; var f = ((string[])e.Data.GetData(DataFormats.FileDrop)).Select(x => { Photo p; return Lib.ByPath.TryGetValue(x, out p) ? p : null; }).Where(p => p != null).ToList(); if (i.Kind == "album") { Lib.AddTo((Album)i.Tag, f); Sidebar(); } else if (i.Kind == "star") { foreach (var p in f) { p.Star = true; Lib.Store(p); } Sidebar(); } else if (i.Kind == "newalbum") Dispatcher.BeginInvoke(new Action(() => NewAlbum(f))); }
        void OnDrop(object o, DragEventArgs e) { if (e.Data.GetDataPresent("ShoeboxPhotos")) return; var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f == null) return; foreach (var x in f.Where(Directory.Exists)) SettingsDlg.Add(x); var one = f.FirstOrDefault(x => File.Exists(x) && Formats.Supported(x)); if (one != null) { var l = Lib.Siblings(one); View.Open(l, l.First(p => p.Path.Equals(one, StringComparison.OrdinalIgnoreCase)), null); } }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (View.Visibility == Visibility.Visible) return; bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0; if (ctrl && e.Key == Key.F) { search.Focus(); search.SelectAll(); e.Handled = true; return; }
            if (search.IsKeyboardFocused) { if (e.Key == Key.Escape) { if (search.Text != "") search.Text = ""; else Grid.Focus(); e.Handled = true; } else if (e.Key == Key.Enter || e.Key == Key.Down) { Grid.Focus(); e.Handled = true; } return; } if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is Slider) return; e.Handled = true;
            if (ctrl) switch (e.Key) { case Key.C: Actions.Copy(Selection(), null); return; case Key.E: Export(); return; case Key.OemPlus: size.Value *= 1.15; return; case Key.OemMinus: size.Value /= 1.15; return; default: e.Handled = false; return; }
            switch (e.Key) { case Key.S: Star(); break; case Key.R: Rotate(shift ? -1 : 1); break; case Key.H: Hold(); break; case Key.T: Tag2(); break; case Key.F5: Play(Selection(), 0); break; case Key.Delete: Delete(); break; default: e.Handled = false; break; }
        }
    }
}
