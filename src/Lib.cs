using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;

namespace Shoebox
{
    public sealed class Album { public string Name { get; set; } public List<string> Paths { get; set; } public Album() { Name = ""; Paths = new List<string>(); } }
    public sealed class UserRec { public bool s { get; set; } public string c { get; set; } public string[] t { get; set; } public string e { get; set; } }
    public sealed class Settings
    {
        public List<string> Roots { get; set; } public string Theme { get; set; } public double ThumbHeight { get; set; } public string Group { get; set; }
        public bool Background { get; set; } public double SlideSeconds { get; set; } public bool KenBurns { get; set; } public bool Info { get; set; }
        public Dictionary<string, UserRec> User { get; set; } public List<Album> Albums { get; set; }
        public Settings()
        {
            Roots = new List<string>(); Theme = "system"; ThumbHeight = 170; Group = "folder"; Background = true; SlideSeconds = 4; KenBurns = true;
            User = new Dictionary<string, UserRec>(); Albums = new List<Album>();
        }
    }
    sealed class Folder { public string Path, Name; public int Count; public DateTime Date; }
    sealed class Section { public string Title, Sub, Key; public List<Photo> Items; }

    static class Lib
    {
        public static string DataDir;
        public static Settings S = new Settings();
        public static List<Photo> All = new List<Photo>();
        public static Dictionary<string, Photo> ByPath = new Dictionary<string, Photo>(StringComparer.OrdinalIgnoreCase);
        public static List<Folder> Folders = new List<Folder>();
        public static event Action Changed, Progress;
        public static volatile bool Scanning, Dirty; public static int ToRead, Read;
        static readonly AutoResetEvent scan = new AutoResetEvent(false); static readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        static DispatcherTimer saver, debounce, ticker; static Dispatcher ui; static readonly object saveLock = new object();
        static string JsonPath { get { return Path.Combine(DataDir, "library.json"); } }
        static string IndexPath { get { return Path.Combine(DataDir, "index.bin"); } }

        // ---- startup ----------------------------------------------------------
        public static void LoadSettings()
        {
            DataDir = Environment.GetEnvironmentVariable("SHOEBOX_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Shoebox");
            Directory.CreateDirectory(DataDir);
            foreach (var f in new[] { JsonPath, JsonPath + ".bak" })
                try { if (File.Exists(f)) { S = Json().Deserialize<Settings>(File.ReadAllText(f)) ?? new Settings(); break; } }
                catch (Exception x) { Log(x); try { File.Copy(f, f + ".damaged", true); } catch { } }
            S.User = new Dictionary<string, UserRec>(S.User ?? new Dictionary<string, UserRec>(), StringComparer.OrdinalIgnoreCase);
            if (S.Albums == null) S.Albums = new List<Album>();
            if (S.Roots == null || S.Roots.Count == 0) S.Roots = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
        }
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

        static bool started;
        public static void Init()
        {
            ui = Dispatcher.CurrentDispatcher; saver = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; saver.Tick += (a, b) => { saver.Stop(); WriteUser(true); };
        }
        public static void Start()
        {
            started = true;
            debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) }; debounce.Tick += (a, b) => { debounce.Stop(); scan.Set(); };
            ticker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; int last = -1;
            ticker.Tick += (a, b) =>
            {
                if (Scanning && Read != last) { last = Read; Raise(); }
                else if (!Scanning && Dirty) { Dirty = false; Raise(); }
                if (Progress != null) Progress();
            };
            ticker.Start();
            LoadIndex();
            new Thread(ScanLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "scan" }.Start();
            Watch(); scan.Set();
        }
        public static void Rescan() { scan.Set(); }
        public static void SetRoots(List<string> r) { S.Roots = r; Save(); Watch(); scan.Set(); }
        static void Watch()
        {
            foreach (var w in watchers) w.Dispose(); watchers.Clear();
            foreach (var r in S.Roots) try
                {
                    if (!Directory.Exists(r)) continue;
                    var w = new FileSystemWatcher(r) { IncludeSubdirectories = true, InternalBufferSize = 65536, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                    Action<string> poke = n => { if (n == null || Formats.Supported(n) || !Path.GetFileName(n).Contains(".")) ui.BeginInvoke(new Action(() => { debounce.Stop(); debounce.Start(); })); };
                    w.Changed += (a, b) => { if (Formats.Supported(b.FullPath)) poke(b.FullPath); }; w.Created += (a, b) => poke(b.FullPath); w.Deleted += (a, b) => poke(b.FullPath); w.Renamed += (a, b) => poke(null); w.Error += (a, b) => poke(null);
                    w.EnableRaisingEvents = true; watchers.Add(w);
                }
                catch (Exception x) { Log(x); }
        }

        // ---- scanning -----------------------------------------------------------
        static void ScanLoop()
        {
            for (; ; )
            {
                scan.WaitOne(); Scanning = true;
                try { Scan(); } catch (Exception x) { Log(x); }
                Scanning = false; ui.BeginInvoke(new Action(() => { Raise(); if (Progress != null) Progress(); }));
            }
        }
        static bool Skip(Native.FindData d)
        {
            return (d.Attributes & 0x6) != 0 || d.Name[0] == '.' || d.Name[0] == '$' || d.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || d.Name.Equals("AppData", StringComparison.OrdinalIgnoreCase);
        }
        static bool Under(string path, string root) { return path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static void Scan()
        {
            var old = ByPath; var list = new List<Photo>(Math.Max(1024, All.Count)); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); bool diff = false;
            var roots = S.Roots.ToList();
            foreach (var root in roots)
            {
                var stack = new Stack<string>(); stack.Push(root.TrimEnd('\\').EndsWith(":") ? root.TrimEnd('\\') + "\\" : root.TrimEnd('\\'));
                while (stack.Count > 0)
                {
                    var dir = stack.Pop(); if (!seen.Add(dir)) continue;
                    var found = new List<Native.FindData>();
                    if (!Native.List(dir, found) && (dir == root || Directory.Exists(dir) || !Directory.Exists(root)))
                    {   // unplugged drive or unreadable folder: keep what we knew instead of forgetting it
                        foreach (var p in All) if ((Under(p.Path, dir)) && seen.Add(p.Path)) list.Add(p);
                        continue;
                    }
                    foreach (var d in found)
                    {
                        if (Skip(d)) continue; var path = Path.Combine(dir, d.Name);
                        if (d.IsDir) { if (!d.IsLink) stack.Push(path); continue; }
                        if (!Formats.Supported(d.Name) || !seen.Add(path)) continue;
                        Photo p;
                        if (!old.TryGetValue(path, out p)) { p = Adopt(new Photo(path)); p.Size = d.Size; p.MTime = d.WriteTicks; p.Cloud = d.IsCloud; diff = true; }
                        else if (p.Size != d.Size || p.MTime != d.WriteTicks || p.Cloud != d.IsCloud) { p.Size = d.Size; p.MTime = d.WriteTicks; p.Cloud = d.IsCloud; p.Meta = false; p.Colors = 0; p.Touch(); diff = true; }
                        list.Add(p);
                    }
                }
            }
            if (diff || list.Count != All.Count) ui.Invoke(new Action(() => Swap(list)));
            var need = list.Where(p => !p.Meta && !p.Cloud).ToList(); if (need.Count == 0) { if (diff) SaveIndex(); return; }
            Read = 0; ToRead = need.Count;
            Parallel.ForEach(need, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, p => { Decoder.EnsureMeta(p); p.Touch(); Interlocked.Increment(ref Read); });
            ToRead = 0; SaveIndex();
        }
        static void Swap(List<Photo> list)
        {
            var d = new Dictionary<string, Photo>(list.Count, StringComparer.OrdinalIgnoreCase); foreach (var p in list) d[p.Path] = p;
            All = list; ByPath = d; Raise();
        }
        public static Photo Adopt(Photo p)
        {
            UserRec u; bool ok; lock (S.User) ok = S.User.TryGetValue(p.Path, out u); if (ok) { p.Star = u.s; p.Caption = u.c ?? ""; p.Tags = u.t ?? new string[0]; p.Edit = string.IsNullOrEmpty(u.e) ? null : Edit.Parse(u.e); }
            return p;
        }
        static void Raise()
        {
            Folders = All.GroupBy(p => p.Dir, StringComparer.OrdinalIgnoreCase).Select(g => new Folder { Path = g.Key, Name = Path.GetFileName(g.Key) == "" ? g.Key : Path.GetFileName(g.Key), Count = g.Count(), Date = g.Max(p => p.Date) }).OrderByDescending(f => f.Date).ToList();
            if (Changed != null) Changed();
        }
        /// <summary>Folder path relative to the watched root, so searching never matches "C:\Users\...".</summary>
        public static string Short(string dir)
        {
            foreach (var r in S.Roots) { var t = r.TrimEnd('\\'); if (dir.StartsWith(t, StringComparison.OrdinalIgnoreCase)) return dir.Substring(t.Length).Trim('\\'); }
            return Path.GetFileName(dir);
        }
        public static void Notify() { Raise(); }

        /// <summary>A photo for any path, in the library or not.</summary>
        public static Photo Find(string path)
        {
            Photo p; if (ByPath.TryGetValue(path, out p)) return p;
            p = new Photo(path); try { var f = new FileInfo(path); p.Size = f.Length; p.MTime = f.LastWriteTimeUtc.Ticks; p.Cloud = ((int)f.Attributes & (0x400000 | 0x40000 | 0x1000)) != 0; } catch { }
            return Adopt(p);
        }
        public static List<Photo> Siblings(string path)
        {
            var found = new List<Native.FindData>(); var dir = Path.GetDirectoryName(path); Native.List(dir, found); var o = new List<Photo>();
            foreach (var d in found.Where(f => !f.IsDir && (f.Attributes & 6) == 0 && Formats.Supported(f.Name)).OrderBy(f => f.Name, Comparer<string>.Create(Native.StrCmpLogicalW)))
            {
                var full = Path.Combine(dir, d.Name); Photo p; if (!ByPath.TryGetValue(full, out p)) p = Adopt(new Photo(full) { Size = d.Size, MTime = d.WriteTicks, Cloud = d.IsCloud }); o.Add(p);
            }
            return o;
        }

        // ---- user data ------------------------------------------------------------
        /// <summary>Call after changing a photo's star, caption, tags or edit.</summary>
        public static void Store(Photo p)
        {
            if (p.Edit != null && p.Edit.IsEmpty) p.Edit = null; p.Touch();
            Photo twin; if (ByPath.TryGetValue(p.Path, out twin) && twin != p) { twin.Star = p.Star; twin.Caption = p.Caption; twin.Tags = p.Tags; twin.Edit = p.Edit; twin.Touch(); }
 lock (S.User)
            if (!p.Star && p.Caption == "" && p.Tags.Length == 0 && p.Edit == null) S.User.Remove(p.Path);
            else S.User[p.Path] = new UserRec { s = p.Star, c = p.Caption == "" ? null : p.Caption, t = p.Tags.Length == 0 ? null : p.Tags, e = p.Edit == null ? null : p.Edit.ToString() };
            Save();
        }
        public static void Save() { if (saver != null) { saver.Stop(); saver.Start(); } }
        static void WriteUser(bool background)
        {
            string s = Json().Serialize(S);
            Action go = () =>
            {
                lock (saveLock) try
                    {
                        var tmp = JsonPath + ".tmp"; using (var f = new FileStream(tmp, FileMode.Create)) { var b = System.Text.Encoding.UTF8.GetBytes(s); f.Write(b, 0, b.Length); f.Flush(true); }
                        if (File.Exists(JsonPath)) File.Replace(tmp, JsonPath, JsonPath + ".bak"); else File.Move(tmp, JsonPath);
                    }
                    catch (Exception x) { Log(x); }
            };
            if (background) Task.Run(go); else go();
        }
        public static void Close() { WriteUser(false); if (started && !Scanning) SaveIndex(); Thumbs.Flush(); }

        public static void Remove(ICollection<Photo> gone)
        {
            var h = new HashSet<Photo>(gone.Where(p => !File.Exists(p.Path))); if (h.Count == 0) return;
            foreach (var p in h) { lock (S.User) S.User.Remove(p.Path); foreach (var a in S.Albums) a.Paths.RemoveAll(x => x.Equals(p.Path, StringComparison.OrdinalIgnoreCase)); }
            Save(); Swap(All.Where(p => !h.Contains(p)).ToList());
        }
        public static void AddTo(Album a, IEnumerable<Photo> ps)
        {
            var have = new HashSet<string>(a.Paths, StringComparer.OrdinalIgnoreCase); foreach (var p in ps) if (have.Add(p.Path)) a.Paths.Add(p.Path); Save();
        }

        // ---- index -----------------------------------------------------------------
        const int Magic = 0x53425834;
        static void LoadIndex()
        {
            try
            {
                if (!File.Exists(IndexPath)) return;
                using (var r = new BinaryReader(new MemoryStream(File.ReadAllBytes(IndexPath))))
                {
                    if (r.ReadInt32() != Magic) return; int n = r.ReadInt32(); var l = new List<Photo>(n);
                    for (int i = 0; i < n; i++)
                    {
                        var p = new Photo(r.ReadString()) { Size = r.ReadInt64(), MTime = r.ReadInt64(), Taken = r.ReadInt64(), W = r.ReadInt32(), H = r.ReadInt32(), Orient = r.ReadByte(), Colors = r.ReadUInt16(), Camera = string.Intern(r.ReadString()) };
                        byte f = r.ReadByte(); p.Meta = (f & 1) != 0; p.Cloud = (f & 2) != 0; l.Add(Adopt(p));
                    }
                    Swap(l);
                }
            }
            catch (Exception x) { Log(x); }
        }
        static void SaveIndex()
        {
            lock (saveLock) try
                {
                    var tmp = IndexPath + ".tmp"; var l = All;
                    using (var w = new BinaryWriter(new BufferedStream(new FileStream(tmp, FileMode.Create), 1 << 18)))
                    {
                        w.Write(Magic); w.Write(l.Count);
                        foreach (var p in l) { w.Write(p.Path); w.Write(p.Size); w.Write(p.MTime); w.Write(p.Taken); w.Write(p.W); w.Write(p.H); w.Write(p.Orient); w.Write(p.Colors); w.Write(p.Camera ?? ""); w.Write((byte)((p.Meta ? 1 : 0) | (p.Cloud ? 2 : 0))); }
                    }
                    if (File.Exists(IndexPath)) File.Replace(tmp, IndexPath, null); else File.Move(tmp, IndexPath);
                }
                catch (Exception x) { Log(x); }
        }
        static int notes;
        /// <summary>Records a recovered problem without letting a damaged folder flood the disk.</summary>
        public static void Note(string what, Exception x) { if (Interlocked.Increment(ref notes) > 40) return; try { lock (saveLock) File.AppendAllText(Path.Combine(DataDir, "notes.txt"), DateTime.Now + " " + what + ": " + x + "\r\n"); } catch { } }
        public static void Log(Exception x) { try { File.AppendAllText(Path.Combine(DataDir, "log.txt"), DateTime.Now + " " + x + "\r\n"); } catch { } }

        // ---- views -------------------------------------------------------------------
        public static List<Section> Build(string view, Album album, string query)
        {
            IEnumerable<Photo> src = All;
            switch (view)
            {
                case "star": src = src.Where(p => p.Star); break;
                case "video": src = src.Where(p => p.Video); break;
                case "edited": src = src.Where(p => p.Edit != null); break;
                case "recent": src = src.OrderByDescending(p => p.MTime).Take(300); break;
                case "album": src = album.Paths.Select(x => { Photo p; return ByPath.TryGetValue(x, out p) ? p : null; }).Where(p => p != null); break;
            }
            if (!string.IsNullOrWhiteSpace(query)) src = Search.Run(src, query);
            var list = src.ToList(); var c = CultureInfo.CurrentCulture;
            if (view == "album" && album != null) return list.Count == 0 ? new List<Section>() : new List<Section> { new Section { Title = album.Name, Sub = Count(list), Items = list, Key = "" } };
            if (view == "recent" && string.IsNullOrWhiteSpace(query)) return list.Count == 0 ? new List<Section>() : new List<Section> { new Section { Title = "Recently added or changed", Sub = Count(list), Items = list, Key = "" } };
            if (S.Group == "folder")
                return list.GroupBy(p => p.Dir, StringComparer.OrdinalIgnoreCase).Select(g => { var i = g.OrderBy(p => p.Date).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(); return new { d = i[i.Count - 1].Date, s = new Section { Title = Path.GetFileName(g.Key) == "" ? g.Key : Path.GetFileName(g.Key), Sub = Range(i) + "   " + Count(i), Items = i, Key = g.Key } }; })
                    .OrderByDescending(x => x.d).Select(x => x.s).ToList();
            bool day = S.Group == "day";
            return list.GroupBy(p => { var d = p.Date; return day ? d.Date : new DateTime(d.Year, d.Month, 1); }).OrderByDescending(g => g.Key)
                .Select(g => { var i = g.OrderByDescending(p => p.Date).ToList(); return new Section { Title = g.Key.ToString(day ? "dddd, d MMMM yyyy" : "MMMM yyyy", c), Sub = Count(i), Items = i, Key = g.Key.Year.ToString() }; }).ToList();
        }
        public static string Count(ICollection<Photo> l)
        {
            int v = l.Count(p => p.Video), n = l.Count - v; Func<int, string, string> f = (k, w) => k.ToString("N0") + " " + w + (k == 1 ? "" : "s");
            return v == 0 ? f(n, "photo") : n == 0 ? f(v, "video") : f(n, "photo") + ", " + f(v, "video");
        }
        static string Range(List<Photo> l)
        {
            var a = l[0].Date; var b = l[l.Count - 1].Date; return a.Date == b.Date ? a.ToString("d MMM yyyy") : a.Year == b.Year && a.Month == b.Month ? a.ToString("MMM yyyy") : a.Year == b.Year ? a.ToString("MMM") + " to " + b.ToString("MMM yyyy") : a.ToString("MMM yyyy") + " to " + b.ToString("MMM yyyy");
        }

        /// <summary>Byte-identical files: grouped by size first, so only real candidates are ever hashed.</summary>
        public static List<Section> Duplicates(Action<int, int> progress)
        {
            var cand = All.Where(p => !p.Cloud && p.Size > 0).GroupBy(p => p.Size).Where(g => g.Count() > 1).SelectMany(g => g).ToList(); int n = 0;
            var hashes = new System.Collections.Concurrent.ConcurrentDictionary<Photo, string>();
            Parallel.ForEach(cand, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p =>
            {
                try { using (var h = SHA1.Create()) using (var f = new FileStream(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 17, FileOptions.SequentialScan)) hashes[p] = Convert.ToBase64String(h.ComputeHash(f)); } catch { }
                int k = Interlocked.Increment(ref n); if (k % 20 == 0) progress(k, cand.Count);
            });
            return hashes.GroupBy(k => k.Value).Where(g => g.Count() > 1).OrderByDescending(g => g.First().Key.Size * (g.Count() - 1))
                .Select(g => { var i = g.Select(k => k.Key).OrderBy(p => p.MTime).ToList(); return new Section { Title = i[0].Name, Sub = i.Count + " identical copies   " + Bytes(i[0].Size) + " each", Items = i, Key = "" }; }).ToList();
        }
        public static string Bytes(long b) { return b >= 1L << 30 ? (b / 1073741824.0).ToString("0.0") + " GB" : b >= 1 << 20 ? (b / 1048576.0).ToString("0.0") + " MB" : Math.Max(1, b / 1024).ToString("N0") + " KB"; }
    }

    static class Search
    {
        public static readonly string[] Colors = { "red", "orange", "yellow", "green", "teal", "blue", "purple", "pink", "black", "white", "gray", "brown" };
        public static IEnumerable<Photo> Run(IEnumerable<Photo> src, string q)
        {
            var words = new List<string>(); int mask = 0; bool star = false, video = false, photo = false, edited = false;
            foreach (var w in q.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (w.StartsWith("color:") || w.StartsWith("colour:"))
                {
                    var c = w.Substring(w.IndexOf(':') + 1).Replace("grey", "gray"); int i = c == "" ? -1 : Array.FindIndex(Colors, x => x.StartsWith(c)); if (i >= 0) mask |= 1 << i;
                }
                else if (w == "is:star" || w == "is:starred") star = true; else if (w == "is:video") video = true; else if (w == "is:photo") photo = true; else if (w == "is:edited") edited = true;
                else words.Add(w);
            }
            return src.AsParallel().AsOrdered().Where(p =>
            {
                if ((star && !p.Star) || (video && !p.Video) || (photo && p.Video) || (edited && p.Edit == null) || (mask != 0 && (p.Colors & mask) != mask)) return false;
                foreach (var w in words) if (p.Hay.IndexOf(w, StringComparison.Ordinal) < 0) return false; return true;
            });
        }
    }
}
