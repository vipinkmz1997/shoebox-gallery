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

namespace Shoebox
{
    sealed partial class Viewer
    {
        sealed class Session { public Photo P; public Edit E; public string Saved; public BitmapSource Base; public bool Live, Busy, Again; public readonly Stack<string> Undo = new Stack<string>(), Redo = new Stack<string>(); public string DragKey; }
        Session session; string tab = "fix"; readonly Dictionary<string, Slider> sliders = new Dictionary<string, Slider>(); bool syncing; ContentControl editBody; Button undoBtn, redoBtn; Edit beforeCrop; double cropAngle;

        void BuildEdit()
        {
            var p = Cur; if (p == null || p.Video) { Mode("edit"); return; }
            session = new Session { P = p, E = (p.Edit ?? new Edit()).Clone(), Saved = p.Edit == null ? "" : p.Edit.ToString() }; var s = session; int box = Math.Min(NeedBox(), 2200);
            Task.Run(() => Decoder.Load(p, box)).ContinueWith(t => { if (session != s || t.IsFaulted || t.Result == null) return; s.Base = t.Result; if (s.Again) Live(); if (tab == "fx") ShowTab("fx"); }, TaskScheduler.FromCurrentSynchronizationContext());
            var d = new DockPanel { Margin = new Thickness(18, 16, 10, 14) }; undoBtn = UI.Btn("\uE7A7", null, "Undo (Ctrl+Z)", Undo); redoBtn = UI.Btn("\uE7A6", null, "Redo (Ctrl+Y)", Redo);
            var head = new DockPanel { Margin = new Thickness(0, 0, 8, 12) }; var ur = UI.Row(undoBtn, redoBtn); DockPanel.SetDock(ur, Dock.Right); head.Children.Add(ur); head.Children.Add(new TextBlock { Text = "Edit", FontFamily = T.Display, FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); DockPanel.SetDock(head, Dock.Top); d.Children.Add(head);
            var tabs = UI.Choice(new[] { "fix", "tune", "fx" }, new[] { "Quick fixes", "Adjust", "Effects" }, tab, ShowTab); DockPanel.SetDock(tabs, Dock.Top); d.Children.Add(tabs);
            var foot = new StackPanel { Margin = new Thickness(0, 12, 8, 0) }; DockPanel.SetDock(foot, Dock.Bottom); var cmp = UI.Btn("\uE890", "Hold to compare", null, null); cmp.PreviewMouseLeftButtonDown += (a, b) => { if (s.Base != null) { Stage.Update(s.Base, p.W, p.H); s.Live = true; } }; cmp.PreviewMouseLeftButtonUp += (a, b) => Live(); cmp.MouseLeave += (a, b) => { if (Mouse.LeftButton == MouseButtonState.Pressed) Live(); };
            var reset = UI.Btn(null, "Reset", "Back to the original", () => { Push(); s.E = new Edit(); Sync(); Live(); }); foot.Children.Add(UI.Row(cmp, reset)); var save = UI.Primary("Save", SaveMenu); save.Margin = new Thickness(0, 8, 0, 0); foot.Children.Add(save); var n = UI.Text("Edits are kept by Shoebox and never touch your file until you save over it.", 11.5, true); n.Margin = new Thickness(0, 10, 0, 0); foot.Children.Add(n); d.Children.Add(foot);
            editBody = new ContentControl { Focusable = false }; d.Children.Add(new ScrollViewer { Content = editBody, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0), Focusable = false }); side.Child = d; ShowTab(tab); Buttons();
        }
        public void ShowTab(string t)
        {
            if (session == null) return; if (Stage.Cropping) EndCrop(true); tab = t; sliders.Clear(); var s = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; editBody.Content = s;
            if (t == "fix")
            {
                Func<string, string, Action, Button> big = (g, n, go) => { var b = UI.Btn(null, n, null, go); b.Height = 78; b.Margin = new Thickness(0, 0, 6, 6); var c = new StackPanel(); var i = UI.Icon(g, 22); i.Margin = new Thickness(0, 0, 0, 8); c.Children.Add(i); c.Children.Add(new TextBlock { Text = n, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center }); b.Content = c; b.SetResourceReference(BackgroundProperty, "Hover"); return b; };
                var g1 = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -6, 0) };
                g1.Children.Add(big("\uE945", "One-click fix", () => Auto(true, true))); g1.Children.Add(big("\uE7A8", "Crop and straighten", BeginCrop)); g1.Children.Add(big("\uE793", "Auto contrast", () => Auto(true, false))); g1.Children.Add(big("\uE790", "Auto color", () => Auto(false, true)));
                g1.Children.Add(big("\uE7AD", "Rotate right", () => Rotate(1))); g1.Children.Add(big("\uE8AB", "Flip", () => { Push(); session.E.FlipH(); Live(); })); s.Children.Add(g1); AddSlider(s, "Shadows", "Fill light", 0, 1); AddSlider(s, "Sharp", "Sharpen", 0, 1);
            }
            else if (t == "tune")
            {
                foreach (var k in new[] { "Exposure,Exposure,-1", "Contrast,Contrast,-1", "Highlights,Highlights,-1", "Shadows,Shadows,-1", "Temp,Warmth,-1", "Tint,Tint,-1", "Sat,Saturation,-1", "Vib,Vibrance,-1", "Sharp,Sharpen,0", "Soft,Soft focus,0", "Vignette,Vignette,-1", "Grain,Film grain,0", "Fade,Fade,0" }) { var q = k.Split(','); AddSlider(s, q[0], q[1], double.Parse(q[2]), 1); }
            }
            else
            {
                var w = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -6, 6) }; s.Children.Add(w); if (session.Base == null) return; var small = Decoder.Shrink(session.Base, 150); var se = session;
                foreach (var f in Engine.Filters)
                {
                    var name = f; var img = new System.Windows.Controls.Image { Stretch = Stretch.UniformToFill, Height = 62, Width = 84, Source = f == "" ? small : Engine.Apply(small, new Edit { Filter = f }) }; var frame = new Border { BorderThickness = new Thickness(2), Child = img, ClipToBounds = true }; if (se.E.Filter == f) frame.SetResourceReference(Border.BorderBrushProperty, "Accent"); else frame.BorderBrush = Brushes.Transparent;
                    var b = UI.Btn(null, f == "" ? "None" : f, null, () => { Push(); se.E.Filter = name; se.E.FilterAmt = 1; Live(); ShowTab("fx"); }); b.Height = 90; b.Padding = new Thickness(0); b.Content = new StackPanel { Children = { frame, new TextBlock { Text = f == "" ? "None" : f, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) } } }; w.Children.Add(b);
                }
                if (se.E.Filter != "") AddSlider(s, "FilterAmt", "Strength", 0, 1);
            }
            Sync();
        }
        void AddSlider(Panel into, string key, string label, double min, double max)
        {
            var g = new Grid { Margin = new Thickness(0, 7, 0, 0) }; var l = UI.Text(label, 12.5, false); var v = UI.Text("", 12, true); v.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(l); g.Children.Add(v);
            var s = new Slider { Minimum = min, Maximum = max, SmallChange = .02, LargeChange = .1, Margin = new Thickness(-6, 1, -6, 0), ToolTip = "Double-click to reset" }; System.Windows.Automation.AutomationProperties.SetName(s, label); sliders[key] = s;
            s.ValueChanged += (a, b) => { v.Text = Math.Round(s.Value * 100).ToString(); if (syncing || session == null) return; if (session.DragKey != key) { Push(); session.DragKey = key; } session.E.Set(key, Math.Round(s.Value, 3)); Live(); };
            s.PreviewMouseLeftButtonUp += (a, b) => { if (session != null) session.DragKey = null; }; s.PreviewMouseDoubleClick += (a, b) => { s.Value = key == "FilterAmt" ? 1 : 0; b.Handled = true; }; v.Text = "0"; into.Children.Add(g); into.Children.Add(s);
        }
        void Sync() { if (session == null) return; syncing = true; foreach (var k in sliders) k.Value.Value = session.E.Get(k.Key); syncing = false; Buttons(); }
        void Buttons() { if (session == null || undoBtn == null) return; undoBtn.IsEnabled = session.Undo.Count > 0; redoBtn.IsEnabled = session.Redo.Count > 0; }
        void Push() { if (session == null) return; session.Undo.Push(session.E.ToString()); session.Redo.Clear(); session.DragKey = null; Buttons(); }
        void Undo() { if (session == null || session.Undo.Count == 0 || Stage.Cropping) return; session.Redo.Push(session.E.ToString()); session.E = Edit.Parse(session.Undo.Pop()); session.DragKey = null; Sync(); Live(); if (tab == "fx") ShowTab(tab); }
        void Redo() { if (session == null || session.Redo.Count == 0 || Stage.Cropping) return; session.Undo.Push(session.E.ToString()); session.E = Edit.Parse(session.Redo.Pop()); Sync(); Live(); if (tab == "fx") ShowTab(tab); }
        void Auto(bool contrast, bool color) { if (session == null || session.Base == null) return; Push(); session.E.Lo = new double[3]; session.E.Hi = new[] { 1.0, 1, 1 }; Engine.Auto(session.Base, session.E, contrast, color); Sync(); Live(); }

        /// <summary>Renders the current recipe off the UI thread, always finishing on the newest slider position.</summary>
        void Live()
        {
            var s = session; if (s == null) return; if (s.Base == null || s.Busy) { s.Again = true; return; } s.Busy = true; s.Again = false; s.Live = true; var e = s.E.Clone(); if (Stage.Cropping) { e.CX = e.CY = 0; e.CW = e.CH = 1; e.Angle = cropAngle; } var b = s.Base;
            Task.Run(() => e.IsEmpty ? b : Engine.Apply(b, e)).ContinueWith(t => { s.Busy = false; if (session != s) return; if (!t.IsFaulted) { int w = s.P.W, h = s.P.H; e.OutSize(ref w, ref h); Stage.Update(t.Result, w, h); } if (s.Again) Live(); }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        /// <summary>Stores the recipe in the library when leaving a picture.</summary>
        void Commit()
        {
            var s = session; if (s == null) return; if (Stage.Cropping) { Stage.Cropping = false; if (beforeCrop != null) s.E = beforeCrop; } string now = s.E.ToString(); if (now == s.Saved) return; s.Saved = now; s.P.Edit = s.E.IsEmpty ? null : s.E.Clone(); Lib.Store(s.P); s.Live = false;
        }

        // ---- crop -----------------------------------------------------------------------
        void BeginCrop()
        {
            var s = session; if (s == null || Stage.Cropping) return; beforeCrop = s.E.Clone(); cropAngle = s.E.Angle; Stage.Cropping = true; Stage.Crop = new Rect(s.E.CX, s.E.CY, s.E.CW, s.E.CH); Stage.CropAspect = 0;
            var b = new StackPanel { Margin = new Thickness(0, 0, 8, 0) }; editBody.Content = b; b.Children.Add(new TextBlock { Text = "Crop and straighten", FontWeight = FontWeights.SemiBold, FontSize = 14 }); var c = Cap("Shape"); b.Children.Add(c); double orig = (double)s.P.W / Math.Max(1, s.P.H); if (s.E.Rot % 2 == 1) orig = 1 / orig;
            var vals = new Dictionary<string, double> { { "Free", 0 }, { "Original", orig }, { "Square", 1 }, { "4:3", 4 / 3.0 }, { "3:2", 1.5 }, { "16:9", 16 / 9.0 }, { "4:5", .8 }, { "2:3", 2 / 3.0 }, { "9:16", 9 / 16.0 } }; var keys = vals.Keys.ToArray(); b.Children.Add(UI.Choice(keys, keys, "Free", k => Stage.SetCropAspect(vals[k])));
            var g = new Grid { Margin = new Thickness(0, 18, 0, 0) }; var v = UI.Text(cropAngle.ToString("0.0") + "\u00B0", 12, true); v.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(UI.Text("Straighten", 12.5, false)); g.Children.Add(v); b.Children.Add(g); var sl = new Slider { Minimum = -15, Maximum = 15, SmallChange = .1, LargeChange = 1, Value = cropAngle, Margin = new Thickness(-6, 1, -6, 0) }; sl.ValueChanged += (x, y) => { cropAngle = Math.Round(sl.Value, 1); v.Text = cropAngle.ToString("0.0") + "\u00B0"; Live(); }; sl.PreviewMouseDoubleClick += (x, y) => { sl.Value = 0; y.Handled = true; }; b.Children.Add(sl);
            var ok = UI.Primary("Apply crop", () => EndCrop(true)); var no = UI.Btn(null, "Cancel", null, () => EndCrop(false)); var r = UI.Row(ok, no); r.Margin = new Thickness(0, 18, 0, 0); no.Margin = new Thickness(8, 0, 0, 0); b.Children.Add(r); Live(); Stage.Refit(true);
        }
        void EndCrop(bool apply)
        {
            if (!Stage.Cropping || session == null) return; Stage.Cropping = false; Stage.Cursor = null; if (apply) { Push(); var c = Stage.Crop; session.E.CX = c.X; session.E.CY = c.Y; session.E.CW = c.Width; session.E.CH = c.Height; session.E.Angle = cropAngle; } beforeCrop = null; Live(); Stage.Refit(true); ShowTab(tab);
        }

        // ---- saving ----------------------------------------------------------------------
        void SaveMenu()
        {
            var p = Cur; if (p == null || p.Video || session == null) return; if (Stage.Cropping) EndCrop(true); Commit(); var m = new ContextMenu(); foreach (string k in new[] { "Raised", "Line", "Text", "Dim" }) m.Resources[k] = Resources[k];
            m.Items.Add(UI.Item("Save as a new copy", null, () => Run("Saved a copy", () => Actions.SaveCopy(p)))); var over = UI.Item("Save over the file (keeps a backup)", null, () => Run("Saved. The original is in the .originals folder", () => { Actions.SaveOver(p); return null; })); over.IsEnabled = p.Edit != null && Actions.CanOverwrite(p); m.Items.Add(over);
            if (Actions.HasBackup(p)) m.Items.Add(UI.Item("Restore the original file", null, () => Run("Original restored", () => { Actions.Restore(p); return null; }))); m.Items.Add(new Separator()); m.Items.Add(UI.Item("Export with options...", "Ctrl+E", () => new ExportDlg(win, new List<Photo> { p }).ShowDialog())); m.PlacementTarget = side; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Center; menuOpen = true; m.Closed += (a, b) => menuOpen = false; m.IsOpen = true;
        }
        void Run(string done, Func<string> job)
        {
            var p = Cur; Task.Run(job).ContinueWith(t => { if (t.IsFaulted) { Lib.Log(t.Exception); Dlg.Ask(win, "Couldn't save", t.Exception.InnerException.Message, "OK"); return; } Lib.Store(p); Lib.Rescan(); if (Cur == p) { session = null; Load(null); } Toast(done); }, TaskScheduler.FromCurrentSynchronizationContext());
        }
    }
}
