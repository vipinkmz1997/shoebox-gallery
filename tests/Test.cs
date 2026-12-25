using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoebox
{
    /// <summary>Drives the real windows off-screen, checks behaviour, saves screenshots and timings.</summary>
    static class Test
    {
        static string outDir; static readonly StreamWriter[] log = new StreamWriter[1]; static int bad;
        static void Say(string s) { log[0].WriteLine(s); log[0].Flush(); }
        static void Check(string n, bool ok, object info = null) { if (!ok) bad++; Say((ok ? "PASS  " : "FAIL  ") + n + (info == null ? "" : "   [" + info + "]")); }
        [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        static void Shot(Window w, string name)
        {
            w.UpdateLayout(); var h = new WindowInteropHelper(w).Handle; double k = UI.Dpi(w); int W = (int)(w.ActualWidth * k), H = (int)(w.ActualHeight * k);
            var rt = new RenderTargetBitmap(W, H, 96 * k, 96 * k, PixelFormats.Pbgra32); var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.DrawRectangle(w.Background == Brushes.Transparent ? Brushes.DimGray : w.Background, null, new Rect(0, 0, w.ActualWidth, w.ActualHeight)); } rt.Render(v); rt.Render((Visual)w.Content);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(rt)); using (var f = File.Create(Path.Combine(outDir, name + ".png"))) e.Save(f);
        }
        static async Task<double> Until(Func<bool> f, int ms) { var s = Stopwatch.StartNew(); while (!f() && s.ElapsedMilliseconds < ms) await Task.Delay(4); return s.Elapsed.TotalMilliseconds; }
        static void Key_(UIElement on, Key k) { var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; on.RaiseEvent(e); if (!e.Handled) on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), 0, k) { RoutedEvent = Keyboard.KeyDownEvent }); }
        static T F<T>(object o, string n) { var f = o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); return (T)f.GetValue(o); }
        static object Call(object o, string n, params object[] a) { return o.GetType().GetMethod(n, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(o, a); }

        public static bool Run(Application app, string[] args)
        {
            int i = Array.IndexOf(args, "--test"); if (i < 0) return false; outDir = args[i + 1]; string photos = args[i + 2]; Directory.CreateDirectory(outDir); log[0] = new StreamWriter(Path.Combine(outDir, "result.txt"));
            Program.Placement = new Rect(-5000, 0, 1440, 900); Lib.S.Roots = new List<string> { photos }; Lib.S.Theme = "dark"; Lib.S.Background = false; T.Apply(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Startup += async (a, b) => { try { await Script(photos); } catch (Exception x) { bad++; Say("CRASH " + x); } Say(bad == 0 ? "ALL PASSED" : bad + " FAILED"); log[0].Close(); app.Shutdown(); }; app.Run(); return true;
        }
        static void Place(Window w) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.WindowState = WindowState.Normal; w.ShowActivated = false; w.ShowInTaskbar = false; w.Left = -5000; w.Top = 0; w.Width = 1440; w.Height = 900; }

        static async Task Script(string photos)
        {
            // ---- pure logic
            var e0 = new Edit { Rot = 1, CX = .1, CY = .2, CW = .5, CH = .4, Exposure = .3, Filter = "Sepia" }; Check("edit round-trips", Edit.Parse(e0.ToString()).ToString() == e0.ToString()); var e4 = e0.Clone(); for (int i = 0; i < 4; i++) e4.Rotate(1); Check("four rotations = identity", e4.ToString() == e0.ToString(), e4);
            var px = new int[6]; for (int i = 0; i < 6; i++) px[i] = i + 1; var s6 = Decoder.Make(px, 3, 2, PixelFormats.Bgr32); Func<Edit, string> ap = q => { var r = Engine.Apply(s6, q); var o = new int[6]; r.CopyPixels(o, r.PixelWidth * 4, 0); return r.PixelWidth + "x" + r.PixelHeight + ":" + string.Join(",", o.Select(c => c & 255)); };
            Check("rotate right pixels", ap(new Edit { Rot = 1 }) == "2x3:4,1,5,2,6,3", ap(new Edit { Rot = 1 })); Check("rotate left pixels", ap(new Edit { Rot = 3 }) == "2x3:3,6,2,5,1,4", ap(new Edit { Rot = 3 })); Check("flip pixels", ap(new Edit { Flip = true }) == "3x2:3,2,1,6,5,4", ap(new Edit { Flip = true })); var rf = new Edit { Rot = 1 }; rf.FlipH(); Check("flip after rotate mirrors what you see", ap(rf) == "2x3:1,4,2,5,3,6", ap(rf));
            Check("date from WhatsApp name", Exif.DateFromName("IMG-20230514-WA0001.jpg") == new DateTime(2023, 5, 14)); Check("no false date", Exif.DateFromName("DSC01234567.jpg") == null);

            // ---- library
            Place(new Window()); var sw = Stopwatch.StartNew(); Lib.Start(); var w = new MainWindow(); Place(w); w.Show(); double tScan = await Until(() => Lib.All.Count > 0 && !Lib.Scanning, 60000); int n = Directory.GetFiles(photos, "*", SearchOption.AllDirectories).Length; Check("all files found", Lib.All.Count == n, Lib.All.Count + "/" + n); Say("TIME  scan and read metadata of " + n + " files: " + tScan.ToString("0") + " ms"); w.Refresh();
            await Until(() => Vis(w), 20000); Say("TIME  first screen of thumbnails, no cache: " + sw.ElapsedMilliseconds + " ms after start"); await Task.Delay(400); Shot(w, "01-library");
            var exif = Lib.All.First(p => p.Name == "IMG_0000.jpg"); Check("camera and date from EXIF", exif.Camera.StartsWith("Google Pixel") && exif.Date.Year == 2024 && exif.Date.Month == 12, exif.Camera + " " + exif.Date); Check("portrait EXIF rotation gives portrait size", Lib.All.Any(p => p.Orient == 6 && p.W == 3000 && p.H == 4000));
            sw.Restart(); int g0 = Thumbs.Generated; Thumbs.Want(2, Lib.All); await Until(() => Thumbs.Pending == 0 && F2(), 120000); await Task.Delay(300); Say("TIME  thumbnails for " + (Thumbs.Generated - g0) + " more files (background, 3 threads): " + sw.ElapsedMilliseconds + " ms");
            // what a second launch does: memory empty, thumbnails come from the disk cache
            var mem = (System.Collections.IDictionary)typeof(Thumbs).GetField("mem", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null); lock (typeof(Thumbs).GetField("L", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)) mem.Clear(); int g1 = Thumbs.Generated; sw.Restart(); w.Grid.Redraw(); await Task.Delay(30); await Until(() => Vis(w), 5000); Check("thumbnails reload from disk cache", Vis(w) && Thumbs.Generated == g1, "regenerated " + (Thumbs.Generated - g1)); Say("TIME  first screen from cache: " + sw.ElapsedMilliseconds + " ms");
            var gr = w.Grid; double full = F<double>(gr, "total"); int frames = 0; sw.Restart(); long worst = 0; for (double y = 0; y < full; y += 260) { long t0 = sw.ElapsedTicks; gr.ScrollTo(y, false); gr.UpdateLayout(); await gr.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); worst = Math.Max(worst, sw.ElapsedTicks - t0); frames++; } Say("TIME  scroll whole library: " + (sw.Elapsed.TotalMilliseconds / frames).ToString("0.0") + " ms average, " + (worst * 1000.0 / Stopwatch.Frequency).ToString("0.0") + " ms worst per step"); gr.ScrollTo(0, false);
            gr.ScrollToSection(Path.Combine(photos, "Garden")); await Until(() => Vis(w), 5000); await Task.Delay(300); Check("sidebar follows scroll", ((SideItem)F<System.Windows.Controls.ListBox>(w, "side").SelectedItem).Text == "Garden", F<System.Windows.Controls.ListBox>(w, "side").SelectedItem);
            Lib.S.Group = "month"; Call(w, "GroupPick"); Call(w, "Rebuild", false); await Task.Delay(500); Shot(w, "02-months"); Lib.S.Group = "folder"; Call(w, "GroupPick"); Call(w, "Rebuild", false);

            // ---- search, stars, albums, tags
            Func<string, int> find = q => { w.Find(q); return gr.Photos.Count; }; Check("search folder", find("himalaya") == 50, gr.Photos.Count); Check("search month", find("may 2025") == 50, gr.Photos.Count); Check("search camera", find("pixel") >= 300, gr.Photos.Count); Check("user path never matches", find("scratchpad") == 0, gr.Photos.Count); int blue = find("color:blue"); Check("color search narrows", blue > 0 && blue < n, blue); await Task.Delay(500); Shot(w, "03-color-blue"); find("");
            gr.Reveal(gr.Photos[3], true); Key_(w, Key.S); Check("S stars", gr.Photos[3].Star); Check("star filter", find("is:star") == 1); find(""); var al = new Album { Name = "Best of 2025" }; Lib.S.Albums.Add(al); Lib.AddTo(al, gr.Photos.Take(12)); Lib.AddTo(al, gr.Photos.Take(12)); Check("album has no repeats", al.Paths.Count == 12); gr.Selected.UnionWith(gr.Photos.Skip(4).Take(5)); Call(w, "TrayUpdate"); w.Refresh(); await Task.Delay(400); Shot(w, "04-selection");
            var d = Lib.Duplicates((a, b) => { }); Check("duplicates grouped", d.Count >= 1 && d.Any(s => s.Items.Count == 3), string.Join(" ", d.Select(s => s.Items.Count)));

            // ---- viewer
            gr.ScrollTo(0, false); gr.ClearSelection(); await Task.Delay(200); var v = w.View; var land = gr.Photos.First(p => p.W > p.H && p.W >= 4000); sw.Restart(); w.OpenPhoto(land, gr.RectOf(land)); await Until(() => v.Stage.Bitmap != null && v.Stage.Bitmap.PixelWidth >= 1400, 8000); Say("TIME  open a 12 MP photo sharp, not preloaded: " + sw.ElapsedMilliseconds + " ms (thumbnail shows at once)"); await Task.Delay(900); Shot(w, "05-viewer");
            var times = new List<double>(); for (int i = 0; i < 12; i++) { sw.Restart(); v.Go(1); await Until(() => v.Stage.Bitmap != null && Math.Max(v.Stage.Bitmap.PixelWidth, v.Stage.Bitmap.PixelHeight) >= Math.Min(1400, Math.Max(v.Cur.W, v.Cur.H)), 5000); times.Add(sw.Elapsed.TotalMilliseconds); await Task.Delay(350); } Say("TIME  next photo, sharp: " + times.OrderBy(t => t).ElementAt(6).ToString("0") + " ms median, " + times.Max().ToString("0") + " ms worst");
            v.Stage.ZoomTo(1, null); await Until(() => v.Stage.Bitmap.PixelWidth >= v.Cur.W, 5000); Check("100% zoom loads full resolution", v.Stage.Bitmap.PixelWidth == v.Cur.W, v.Stage.Bitmap.PixelWidth); v.Stage.Refit(false); Check("refit", v.Stage.IsFit);
            var before = new[] { v.Cur.W, v.Cur.H }; Key_(v, Key.R); int ow, oh; v.Cur.OutSize(out ow, out oh); Check("R rotates", ow == before[1] && oh == before[0]); await Task.Delay(600); Key_(v, Key.R); Key_(v, Key.R); Key_(v, Key.R); Check("four turns leave no edit", v.Cur.Edit == null, v.Cur.Edit); await Task.Delay(500);
            v.Mode("info"); await Task.Delay(500); Shot(w, "06-info"); v.Mode("info");

            // ---- edit
            v.Mode("edit"); await Until(() => Ses(v) != null, 1000); await Until(() => F<BitmapSource>(Ses(v), "Base") != null, 5000); await Task.Delay(200); Call(v, "Auto", true, true); await Task.Delay(500); Shot(w, "07-edit"); v.ShowTab("fx"); await Task.Delay(300); Shot(w, "08-effects"); v.ShowTab("tune"); await Task.Delay(200); Shot(w, "09-adjust");
            var bs = F<BitmapSource>(Ses(v), "Base"); var heavy = new Edit { Exposure = .2, Sat = .2, Filter = "Cinema", Vignette = .4 }; sw.Restart(); for (int i = 0; i < 10; i++) Engine.Apply(bs, heavy); Say("TIME  live edit preview: " + (sw.ElapsedMilliseconds / 10.0).ToString("0") + " ms per update at " + bs.PixelWidth + "x" + bs.PixelHeight);
            Call(v, "BeginCrop"); v.Stage.SetCropAspect(1); await Task.Delay(700); Shot(w, "10-crop"); Call(v, "EndCrop", true); await Task.Delay(500); v.Mode("edit"); var ed = v.Cur; ed.OutSize(out ow, out oh); Check("crop to square saved", ed.Edit != null && Math.Abs(ow - oh) <= 1, ow + "x" + oh); await Task.Delay(600); Shot(w, "11-cropped");
            string orig = Hash(ed.Path); var copy = Actions.SaveCopy(ed); var ci = Exif.Read(copy); Check("save copy leaves original alone", Hash(ed.Path) == orig && ci.W == ow && ci.H == oh, ci.W + "x" + ci.H); Check("copy keeps EXIF, orientation reset", ci.Camera == ed.Camera && ci.Orient == 1 && ci.Taken.HasValue && ci.Lat.HasValue, ci.Camera + " " + ci.Orient); var full2 = Decoder.Render(ed, 0, ed.Edit); var nog = Path.Combine(outDir, "nogps.jpg"); Decoder.Save(full2, nog, 90, ed, false); var ng = Exif.Read(nog); Check("export removes location", !ng.Lat.HasValue && ng.Camera != "", ng.Camera);
            Actions.SaveOver(ed); Check("save over applies edit", ed.W == ow && ed.Edit == null && Actions.HasBackup(ed)); Actions.Restore(ed); Check("restore brings back identical bytes", Hash(ed.Path) == orig && !Actions.HasBackup(ed));

            var er = Exif.Read(Path.Combine(photos, "Odd files", "pano.jpg")); Check("exposure facts", Math.Abs(er.FNumber - 1.8) < .001 && Math.Abs(er.Exposure - .004) < 1e-6 && er.Iso == 100 && Math.Abs(er.Focal - 6.9) < .001, er.FNumber + " " + er.Exposure + " " + er.Iso + " " + er.Focal);
            // ---- awkward files
            foreach (var name in new[] { "alpha.png", "anim.gif", "pic.webp", "scan.tif", "pano.jpg", "#hash %20 ünï दीवाली.jpg" }) { var p = Lib.All.FirstOrDefault(q => q.Name == name); BitmapSource b = null; if (p != null) b = Decoder.Render(p, 800, null); Check("decodes " + name, b != null && p.W > 0, b == null ? "null" : b.PixelWidth + "x" + b.PixelHeight + " of " + p.W); }
            Check("gif frames", Gif.Load(Lib.All.First(q => q.Name == "anim.gif").Path).Count >= 9); foreach (var name in new[] { "broken.jpg", "empty.jpg" }) { var p = Lib.All.First(q => q.Name == name); v.Open(new[] { p }, p, null); await Task.Delay(700); Check(name + " shows a message", F<System.Windows.Controls.TextBlock>(v, "message").Visibility == Visibility.Visible); } v.CloseMe();

            // ---- live folder changes
            string fresh = Path.Combine(photos, "Garden", "new arrival.jpg"); File.Copy(copy, fresh); await Until(() => Lib.ByPath.ContainsKey(fresh) && !Lib.Scanning, 9000); Check("new file appears by itself", Lib.ByPath.ContainsKey(fresh)); File.Delete(fresh); File.Delete(copy); await Until(() => !Lib.ByPath.ContainsKey(fresh), 9000); Check("deleted file disappears", !Lib.ByPath.ContainsKey(fresh));

            // ---- collage, themes, quick window, dialogs
            var cw = new CollageWin(w, gr.Photos.Take(14).ToList()); Place(cw); cw.Width = 1100; cw.Height = 740; cw.Show(); await Task.Delay(2500); Shot(cw, "12-collage"); foreach (var st in new[] { "Pile", "Grid" }) { cw.GetType().GetField("style", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(cw, st); Call(cw, "Draw"); await Task.Delay(200); Shot(cw, "13-collage-" + st); } string saved = null; bool fin = false; cw.Save(f => { saved = f; fin = true; }); await Until(() => fin, 40000); Check("collage saves", saved != null && new FileInfo(saved).Length > 200000, saved); cw.Close();
            Lib.S.Theme = "light"; T.Apply(); w.Refresh(); await Task.Delay(500); Shot(w, "14-light"); var sd = new SettingsDlg(w); Place(sd); sd.Width = 540; sd.Height = double.NaN; sd.SizeToContent = SizeToContent.Height; sd.Show(); await Task.Delay(300); Shot(sd, "15-settings"); sd.Close(); var xd = new ExportDlg(w, gr.Photos.Take(3).ToList()); Place(xd); xd.Width = 480; xd.SizeToContent = SizeToContent.Height; xd.Show(); await Task.Delay(300); Shot(xd, "16-export"); xd.Close(); Lib.S.Theme = "dark"; T.Apply();
            var q1 = new QuickWindow(land.Path); Place(q1); q1.Show(); await Until(() => q1.View.Stage.Bitmap != null, 5000); await Task.Delay(900); Shot(q1, "17-quick"); q1.Close();

            // ---- scale: 100,000 photos
            var many = Enumerable.Range(0, 100000).Select(i => new Photo(@"X:\big\album " + (i / 250) + @"\p" + i + ".jpg") { W = 4000, H = i % 3 == 0 ? 5300 : 3000, Meta = true, Taken = new DateTime(2010, 1, 1).AddHours(i).Ticks, Camera = "Pixel" }).ToList(); var keep = Lib.All; Lib.All = many; sw.Restart(); var secs = Lib.Build("all", null, ""); long tb = sw.ElapsedMilliseconds; sw.Restart(); gr.Show(secs, false); gr.UpdateLayout(); long tl = sw.ElapsedMilliseconds; sw.Restart(); Lib.Build("all", null, "march 2015"); long ts1 = sw.ElapsedMilliseconds; sw.Restart(); Lib.Build("all", null, "album 77"); long ts2 = sw.ElapsedMilliseconds; Say("TIME  100,000 photos: group " + tb + " ms, lay out " + tl + " ms, first search " + ts1 + " ms, later search " + ts2 + " ms"); sw.Restart(); for (int i = 0; i < 100; i++) { gr.ScrollTo(i * 9000, false); gr.UpdateLayout(); } Say("TIME  100,000 photos: " + (sw.ElapsedMilliseconds / 100.0).ToString("0.0") + " ms per scroll step"); Lib.All = keep;
            var notes = Path.Combine(Lib.DataDir, "notes.txt"); var bn = File.Exists(notes) ? File.ReadAllLines(notes).Where(x => x.Contains(" decode ") || x.Contains("cached")).Where(x => !x.Contains("p99") && !x.Contains(@"X:\")).ToList() : new List<string>(); Check("only the two damaged files needed a fallback", bn.All(x => x.Contains("0x0")), string.Join(" | ", bn.Take(4)));
            Check("nothing logged as an error", !File.Exists(Path.Combine(Lib.DataDir, "log.txt"))); Process me = Process.GetCurrentProcess(); Say("MEM   " + (me.PrivateMemorySize64 >> 20) + " MB private"); w.Close();
        }
        static object Ses(Viewer v) { return F<object>(v, "session"); } static bool F2() { var b = (HashSet<Photo>)typeof(Thumbs).GetField("busy", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null); return b.Count == 0; }
        static bool Vis(MainWindow w) { double a; var l = ((IList<Photo>[])typeof(Thumbs).GetField("want", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null))[1]; return l.Count > 0 && l.Take(20).All(p => Thumbs.Peek(p, out a) != null || p.Size < 2000); }
        static string Hash(string f) { using (var h = System.Security.Cryptography.SHA1.Create()) return Convert.ToBase64String(h.ComputeHash(File.ReadAllBytes(f))); }
    }
}
