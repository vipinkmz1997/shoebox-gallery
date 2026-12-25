using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Shoebox
{
    sealed class Photo
    {
        public string Path, Name, Dir, Camera = "";
        public long Size, MTime, Taken;
        public int W, H; public byte Orient = 1;
        public bool Meta, Cloud, Video;
        public ushort Colors;
        // user data, mirrored from Lib.User
        public bool Star; public string Caption = ""; public string[] Tags = new string[0]; public Edit Edit;
        ulong key; string hay;

        public Photo(string path)
        {
            Path = path; Name = System.IO.Path.GetFileName(path); Dir = System.IO.Path.GetDirectoryName(path);
            Video = Formats.IsVideo(path);
        }
        public DateTime Date { get { return new DateTime(Taken > 0 ? Taken : new DateTime(MTime, DateTimeKind.Utc).ToLocalTime().Ticks); } }
        public void Touch() { key = 0; hay = null; }

        /// <summary>Identity of the rendered picture: file version plus its edits.</summary>
        public ulong Key
        {
            get
            {
                if (key != 0) return key;
                ulong h = 14695981039346656037UL;
                unchecked
                {
                    foreach (char c in Path) { h ^= char.ToLowerInvariant(c); h *= 1099511628211UL; }
                    h ^= (ulong)MTime; h *= 1099511628211UL; h ^= (ulong)Size; h *= 1099511628211UL;
                    if (Edit != null) foreach (char c in Edit.ToString()) { h ^= c; h *= 1099511628211UL; }
                }
                return key = h == 0 ? 1 : h;
            }
        }
        /// <summary>Displayed size after orientation and edits.</summary>
        public void OutSize(out int w, out int h)
        {
            w = W; h = H;
            if (w <= 0 || h <= 0) { w = Video ? 1600 : 1500; h = Video ? 900 : 1000; }
            if (Edit != null) Edit.OutSize(ref w, ref h);
        }
        public double Aspect { get { int w, h; OutSize(out w, out h); return (double)w / h; } }

        public string Hay
        {
            get
            {
                if (hay != null) return hay;
                var d = Date; var c = CultureInfo.InvariantCulture;
                return hay = (Lib.Short(Dir) + "\\" + Name + "\n" + Caption + "\n" + string.Join(" ", Tags) + "\n" + Camera + "\n"
                    + d.ToString("d MMMM yyyy", c) + " " + d.ToString("yyyy-MM-dd dddd", c)).ToLowerInvariant();
            }
        }
    }

    static class Formats
    {
        static readonly HashSet<string> Img = Set(".jpg .jpeg .jpe .jfif .png .bmp .dib .gif .tif .tiff .webp .heic .heif .avif .jxl .ico .jxr .wdp");
        static readonly HashSet<string> Raw = Set(".cr2 .cr3 .nef .arw .dng .orf .rw2 .raf .pef .srw .nrw .crw");
        static readonly HashSet<string> Vid = Set(".mp4 .mov .m4v .avi .mkv .wmv .webm .3gp .mts .m2ts .mpg .mpeg");
        static HashSet<string> Set(string s) { return new HashSet<string>(s.Split(' '), StringComparer.OrdinalIgnoreCase); }
        static string Ext(string p) { int i = p.LastIndexOf('.'); return i < 0 ? "" : p.Substring(i); }
        public static bool IsVideo(string p) { return Vid.Contains(Ext(p)); }
        public static bool IsRaw(string p) { return Raw.Contains(Ext(p)); }
        public static bool IsJpeg(string p) { var e = Ext(p).ToLowerInvariant(); return e == ".jpg" || e == ".jpeg" || e == ".jpe" || e == ".jfif"; }
        public static bool IsGif(string p) { return Ext(p).Equals(".gif", StringComparison.OrdinalIgnoreCase); }
        public static bool Supported(string p) { var e = Ext(p); return Img.Contains(e) || Raw.Contains(e) || Vid.Contains(e); }
        public static IEnumerable<string> Images { get { return Img.Where(e => e != ".ico").Concat(Raw); } }
    }

    /// <summary>A non-destructive recipe. The original file is never touched until the user saves over it.</summary>
    sealed class Edit
    {
        public int Rot; public bool Flip; public double Angle;
        public double CX, CY, CW = 1, CH = 1;
        public double Exposure, Contrast, Highlights, Shadows, Temp, Tint, Sat, Vib, Sharp, Vignette, Grain, Fade, Soft;
        public string Filter = ""; public double FilterAmt = 1;
        public double[] Lo = { 0, 0, 0 }, Hi = { 1, 1, 1 }; // auto levels

        public static readonly string[] Sliders = { "Exposure", "Contrast", "Highlights", "Shadows", "Temp", "Tint", "Sat", "Vib", "Sharp", "Vignette", "Grain", "Fade", "Soft" };
        public double Get(string n)
        {
            switch (n)
            {
                case "Exposure": return Exposure; case "Contrast": return Contrast; case "Highlights": return Highlights; case "Shadows": return Shadows;
                case "Temp": return Temp; case "Tint": return Tint; case "Sat": return Sat; case "Vib": return Vib; case "Sharp": return Sharp;
                case "Vignette": return Vignette; case "Grain": return Grain; case "Fade": return Fade; case "Soft": return Soft; case "FilterAmt": return FilterAmt; case "Angle": return Angle;
            }
            return 0;
        }
        public void Set(string n, double v)
        {
            switch (n)
            {
                case "Exposure": Exposure = v; break; case "Contrast": Contrast = v; break; case "Highlights": Highlights = v; break; case "Shadows": Shadows = v; break;
                case "Temp": Temp = v; break; case "Tint": Tint = v; break; case "Sat": Sat = v; break; case "Vib": Vib = v; break; case "Sharp": Sharp = v; break;
                case "Vignette": Vignette = v; break; case "Grain": Grain = v; break; case "Fade": Fade = v; break; case "Soft": Soft = v; break; case "FilterAmt": FilterAmt = v; break; case "Angle": Angle = v; break;
            }
        }
        public bool HasCrop { get { return CX > 0 || CY > 0 || CW < 1 || CH < 1; } }
        public bool HasLevels { get { return Lo.Any(v => v != 0) || Hi.Any(v => v != 1); } }
        public bool HasGeometry { get { return Rot != 0 || Flip || Angle != 0 || HasCrop; } }
        public bool HasTone { get { return HasLevels || Filter != "" || Sliders.Any(s => Get(s) != 0); } }
        public bool IsEmpty { get { return !HasGeometry && !HasTone; } }

        public void OutSize(ref int w, ref int h)
        {
            if (Rot % 2 == 1) { int t = w; w = h; h = t; }
            w = Math.Max(1, (int)Math.Round(w * CW)); h = Math.Max(1, (int)Math.Round(h * CH));
        }
        public void Rotate(int quarter)
        {
            for (int i = 0; i < ((quarter % 4) + 4) % 4; i++)
            {   // keep the crop glued to the same picture content
                double x = 1 - CY - CH, y = CX, w = CH, h = CW; CX = Math.Max(0, x); CY = y; CW = w; CH = h; Rot = (Rot + 1) % 4;
            }
        }
        public void FlipH() { CX = Math.Max(0, 1 - CX - CW); Angle = -Angle; if (Rot % 2 == 1) Rot = (Rot + 2) % 4; Flip = !Flip; }
        public Edit Clone() { return Parse(ToString()); }
        public override string ToString()
        {
            var s = new StringBuilder(); var c = CultureInfo.InvariantCulture;
            Action<string, double> put = (k, v) => s.Append(k).Append('=').Append(v.ToString("0.#####", c)).Append(';');
            if (Rot != 0) put("Rot", Rot); if (Flip) put("Flip", 1); if (Angle != 0) put("Angle", Angle);
            if (HasCrop) { put("CX", CX); put("CY", CY); put("CW", CW); put("CH", CH); }
            foreach (var n in Sliders) if (Get(n) != 0) put(n, Get(n));
            if (Filter != "") { s.Append("Filter=").Append(Filter).Append(';'); if (FilterAmt != 1) put("FilterAmt", FilterAmt); }
            if (HasLevels) for (int i = 0; i < 3; i++) { put("Lo" + i, Lo[i]); put("Hi" + i, Hi[i]); }
            return s.ToString();
        }
        public static Edit Parse(string s)
        {
            var e = new Edit(); if (string.IsNullOrEmpty(s)) return e;
            foreach (var kv in s.Split(';'))
            {
                int i = kv.IndexOf('='); if (i < 0) continue;
                string k = kv.Substring(0, i), v = kv.Substring(i + 1);
                if (k == "Filter") { e.Filter = v; continue; }
                double d; if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) continue;
                switch (k)
                {
                    case "Rot": e.Rot = ((int)d % 4 + 4) % 4; break; case "Flip": e.Flip = d != 0; break;
                    case "CX": e.CX = d; break; case "CY": e.CY = d; break; case "CW": e.CW = d; break; case "CH": e.CH = d; break;
                    case "Lo0": case "Lo1": case "Lo2": e.Lo[k[2] - '0'] = d; break;
                    case "Hi0": case "Hi1": case "Hi2": e.Hi[k[2] - '0'] = d; break;
                    default: e.Set(k, d); break;
                }
            }
            return e;
        }
    }

    sealed class ExifInfo
    {
        public int W, H; public byte Orient = 1; public DateTime? Taken;
        public string Make = "", Model = "", Lens = ""; public double Exposure, FNumber, Iso, Focal; public double? Lat, Lon;
        public string Camera { get { return Model.StartsWith(Make, StringComparison.OrdinalIgnoreCase) || Make == "" ? Model : Make + " " + Model; } }
    }

    /// <summary>Header-only metadata reader. Touches a few KB per file, so indexing stays fast.</summary>
    static class Exif
    {
        static readonly Regex NameDate = new Regex(@"(?<!\d)((?:19|20)\d\d)[-_.]?(0[1-9]|1[0-2])[-_.]?(0[1-9]|[12]\d|3[01])(?!\d)(?:[-_ T.]*(?:at )?([01]\d|2[0-3])[-_.]?([0-5]\d)[-_.]?([0-5]\d))?", RegexOptions.Compiled);
        public static DateTime? DateFromName(string name)
        {
            var m = NameDate.Match(name); if (!m.Success) return null;
            try
            {
                Func<int, int> g = i => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
                var d = new DateTime(g(1), g(2), g(3), g(4), g(5), g(6)); return d > DateTime.Now.AddDays(2) ? (DateTime?)null : d;
            }
            catch { return null; }
        }
        public static ExifInfo Read(string path)
        {
            var o = new ExifInfo();
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 16384))
                {
                    var b = new byte[32]; int n = Fill(f, b, 32); if (n < 12) return o;
                    if (b[0] == 0xFF && b[1] == 0xD8) { f.Position = 2; Jpeg(f, o); }
                    else if (b[0] == 0x89 && b[1] == 'P') { o.W = Be32(b, 16); o.H = Be32(b, 20); }
                    else if (b[0] == 'G' && b[1] == 'I' && b[2] == 'F') { o.W = b[6] | b[7] << 8; o.H = b[8] | b[9] << 8; }
                    else if (b[0] == 'B' && b[1] == 'M') { o.W = BitConverter.ToInt32(b, 18); o.H = Math.Abs(BitConverter.ToInt32(b, 22)); }
                    else if (b[0] == 'R' && b[1] == 'I' && b[8] == 'W' && b[9] == 'E') Webp(b, o);
                    else Wic(f, path, o);
                }
            }
            catch { }
            if (o.Orient < 1 || o.Orient > 8) o.Orient = 1;
            if (o.Orient >= 5) { int t = o.W; o.W = o.H; o.H = t; }
            return o;
        }
        static void Webp(byte[] b, ExifInfo o)
        {
            if (b[15] == 'X') { o.W = 1 + (b[24] | b[25] << 8 | b[26] << 16); o.H = 1 + (b[27] | b[28] << 8 | b[29] << 16); }
            else if (b[15] == 'L') { uint v = BitConverter.ToUInt32(b, 21); o.W = 1 + (int)(v & 0x3FFF); o.H = 1 + (int)(v >> 14 & 0x3FFF); }
            else { o.W = (b[26] | b[27] << 8) & 0x3FFF; o.H = (b[28] | b[29] << 8) & 0x3FFF; }
        }
        static void Wic(Stream f, string path, ExifInfo o)
        {
            f.Position = 0;
            var d = System.Windows.Media.Imaging.BitmapDecoder.Create(f, System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation | System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile, System.Windows.Media.Imaging.BitmapCacheOption.None);
            var fr = d.Frames[0]; o.W = fr.PixelWidth; o.H = fr.PixelHeight;
            var m = fr.Metadata as System.Windows.Media.Imaging.BitmapMetadata; if (m == null) return;
            // The Windows HEIF and RAW codecs hand back upright pixels already, so only TIFF needs its orientation flag.
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".tif" || ext == ".tiff") try { object q = m.GetQuery("/ifd/{ushort=274}"); if (q is ushort) o.Orient = (byte)(ushort)q; } catch { }
            try { DateTime t; if (m.DateTaken != null && DateTime.TryParse(m.DateTaken, out t)) o.Taken = t; } catch { }
            try { o.Model = (m.CameraModel ?? "").Trim(); o.Make = (m.CameraManufacturer ?? "").Trim(); } catch { }
        }
        static int Fill(Stream f, byte[] b, int n) { int t = 0, r; while (t < n && (r = f.Read(b, t, n - t)) > 0) t += r; return t; }
        static int Be32(byte[] b, int i) { return b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]; }
        static void Jpeg(FileStream f, ExifInfo o)
        {
            for (int guard = 0; guard < 500; guard++)
            {
                int c = f.ReadByte(); if (c < 0) return; if (c != 0xFF) continue;
                while ((c = f.ReadByte()) == 0xFF) { }
                if (c < 0 || c == 0xD9 || c == 0xDA) return;
                if (c == 0 || c == 1 || (c >= 0xD0 && c <= 0xD8)) continue;
                int len = f.ReadByte() << 8 | f.ReadByte(); if (len < 2) return; len -= 2; long next = f.Position + len;
                if (c == 0xE1 && len > 14)
                {
                    var b = new byte[len]; if (Fill(f, b, len) < len) return;
                    if (b[0] == 'E' && b[1] == 'x' && b[2] == 'i' && b[3] == 'f') try { Tiff(b, 6, o); } catch { }
                }
                else if (c >= 0xC0 && c <= 0xCF && c != 0xC4 && c != 0xC8 && c != 0xCC)
                {
                    var b = new byte[5]; Fill(f, b, 5); o.H = b[1] << 8 | b[2]; o.W = b[3] << 8 | b[4]; return;
                }
                f.Position = next;
            }
        }
        static void Tiff(byte[] b, int s, ExifInfo o)
        {
            bool le = b[s] == 'I';
            Func<int, int> u16 = i => le ? b[i] | b[i + 1] << 8 : b[i] << 8 | b[i + 1];
            Func<int, long> u32 = i => le ? BitConverter.ToUInt32(b, i) : (uint)Be32(b, i);
            Func<int, double> rat = i => { double d = u32(i + 4); return d == 0 ? 0 : u32(i) / d; };
            Action<int, int> ifd = null;
            string latRef = "N", lonRef = "E";
            ifd = (off, kind) =>
            {
                int n = u16(off);
                for (int i = 0; i < n; i++)
                {
                    int e = off + 2 + i * 12; if (e + 12 > b.Length) return;
                    int tag = u16(e), type = u16(e + 2); long cnt = u32(e + 4);
                    int size = type == 3 || type == 8 ? 2 : type == 4 || type == 9 || type == 11 ? 4 : type == 5 || type == 10 || type == 12 ? 8 : 1;
                    int v = cnt * size <= 4 ? e + 8 : s + (int)u32(e + 8);
                    if (v < 0 || v + Math.Min(cnt * size, 1 << 20) > b.Length) continue;
                    Func<string> str = () => Encoding.UTF8.GetString(b, v, (int)cnt).Split('\0')[0].Trim();
                    if (kind == 0)
                    {
                        if (tag == 0x10F) o.Make = str(); else if (tag == 0x110) o.Model = str(); else if (tag == 0x112) o.Orient = (byte)u16(v);
                        else if (tag == 0x132 && o.Taken == null) o.Taken = Date(str());
                        else if (tag == 0x8769) ifd(s + (int)u32(v), 1); else if (tag == 0x8825) ifd(s + (int)u32(v), 2);
                    }
                    else if (kind == 1)
                    {
                        if ((tag == 0x829A || tag == 0x829D || tag == 0x920A) && type != 5 && type != 10) continue;
                        if (tag == 0x9003) o.Taken = Date(str()) ?? o.Taken; else if (tag == 0x829A) o.Exposure = rat(v); else if (tag == 0x829D) o.FNumber = rat(v);
                        else if (tag == 0x8827) o.Iso = type == 4 ? u32(v) : u16(v); else if (tag == 0x920A) o.Focal = rat(v); else if (tag == 0xA434) o.Lens = str();
                    }
                    else
                    {
                        if (tag == 1) latRef = str(); else if (tag == 3) lonRef = str();
                        else if ((tag == 2 || tag == 4) && cnt == 3)
                        {
                            double d = rat(v) + rat(v + 8) / 60 + rat(v + 16) / 3600;
                            if (tag == 2) o.Lat = latRef == "S" ? -d : d; else o.Lon = lonRef == "W" ? -d : d;
                        }
                    }
                }
            };
            ifd(s + (int)u32(s + 4), 0);
            if (o.Lat == 0 && o.Lon == 0) o.Lat = o.Lon = null;
        }
        static DateTime? Date(string s)
        {
            DateTime d; return DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Year > 1900 ? (DateTime?)d : null;
        }
    }
}
