using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoebox
{
    static class Decoder
    {
        public static byte[] ReadAll(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1))
            {
                var b = new byte[f.Length]; int t = 0, r; while (t < b.Length && (r = f.Read(b, t, b.Length - t)) > 0) t += r; return b;
            }
        }
        /// <summary>Decodes upright pixels, at most box px on the long edge (0 = full size). JPEGs use the codec's fast scaled decode.</summary>
        public static BitmapSource Load(Photo p, int box)
        {
            EnsureMeta(p);
            if (p.Video || (p.Cloud && box > 0 && box <= 512)) return Native.ShellThumb(p.Path, box == 0 ? 1024 : box);
            try
            {
                var ms = new MemoryStream(ReadAll(p.Path), false);
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; // never add IgnoreImageCache here: with a StreamSource, WPF throws on its missing Uri
                int w = p.W, h = p.H; if (p.Orient >= 5) { int t = w; w = h; h = t; }
                if (box == 0 && (long)w * h > 120000000L) box = (int)(Math.Max(w, h) * Math.Sqrt(120000000.0 / ((double)w * h)));
                if (box > 0 && Math.Max(w, h) > box) { if (w >= h) bi.DecodePixelWidth = box; else bi.DecodePixelHeight = box; }
                bi.StreamSource = ms; bi.EndInit();
                BitmapSource s = bi;
                var m = Orientation(p.Orient); if (!m.IsIdentity) s = new TransformedBitmap(bi, new MatrixTransform(m));
                return Flatten(s, false);
            }
            catch (OutOfMemoryException) { throw; }
            catch (Exception x) { Lib.Note("decode " + System.IO.Path.GetExtension(p.Path) + " " + p.W + "x" + p.H + " at " + box, x); return Native.ShellThumb(p.Path, box == 0 ? 1600 : box); }
        }
        public static void EnsureMeta(Photo p)
        {
            if (p.Meta || p.Cloud) return;
            if (!p.Video)
            {
                var x = Exif.Read(p.Path); p.W = x.W; p.H = x.H; p.Orient = x.Orient; p.Camera = string.Intern(x.Camera ?? "");
                var d = x.Taken ?? Exif.DateFromName(p.Name); p.Taken = d.HasValue ? d.Value.Ticks : 0;
            }
            else { var d = Exif.DateFromName(p.Name); p.Taken = d.HasValue ? d.Value.Ticks : 0; }
            p.Meta = true;
        }
        static Matrix Orientation(int o)
        {
            switch (o)
            {
                case 2: return new Matrix(-1, 0, 0, 1, 0, 0); case 3: return new Matrix(-1, 0, 0, -1, 0, 0); case 4: return new Matrix(1, 0, 0, -1, 0, 0);
                case 5: return new Matrix(0, 1, 1, 0, 0, 0); case 6: return new Matrix(0, 1, -1, 0, 0, 0); case 7: return new Matrix(0, -1, -1, 0, 0, 0); case 8: return new Matrix(0, -1, 1, 0, 0, 0);
            }
            return Matrix.Identity;
        }
        /// <summary>Copies to a frozen, self-contained 96-dpi bitmap that is free to cross threads.</summary>
        public static BitmapSource Flatten(BitmapSource s, bool opaque)
        {
            bool alpha = !opaque && (s.Format == PixelFormats.Bgra32 || s.Format == PixelFormats.Pbgra32 || s.Format == PixelFormats.Rgba64 || s.Format == PixelFormats.Prgba64
                || (s.Palette != null && s.Palette.Colors.Any(c => c.A < 255)));
            var f = alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32;
            if (s.Format != f) s = new FormatConvertedBitmap(s, f, null, 0);
            int w = s.PixelWidth, h = s.PixelHeight; var px = new int[w * h];
            s.CopyPixels(px, w * 4, 0);
            return Make(px, w, h, f);
        }
        public static BitmapSource Make(int[] px, int w, int h, PixelFormat f)
        {
            var b = BitmapSource.Create(w, h, 96, 96, f, null, px, w * 4); b.Freeze(); return b;
        }
        public static BitmapSource Render(Photo p, int box, Edit e)
        {
            int src = box;
            if (box > 0 && e != null && e.HasCrop) src = (int)Math.Min(20000, box / Math.Max(0.02, Math.Min(e.CW, e.CH)));
            var s = Load(p, src);
            if (s == null || e == null || e.IsEmpty) return s;
            s = Engine.Apply(s, e);
            return s;
        }
        public static ushort Classify(BitmapSource s)
        {   // coarse colour index that powers "color:blue"
            int w = s.PixelWidth, h = s.PixelHeight; var px = new int[w * h]; s.CopyPixels(px, w * 4, 0);
            var n = new int[Search.Colors.Length]; int tot = 0;
            for (int i = 0; i < px.Length; i += 11)
            {
                int c = px[i], r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn; tot++;
                if (mx < 45) { n[8]++; continue; }
                if (d < 28 || d < mx * .14) { n[mx > 205 ? 9 : 10]++; continue; }
                double hue = mx == r ? 60.0 * (g - b) / d : mx == g ? 120 + 60.0 * (b - r) / d : 240 + 60.0 * (r - g) / d; if (hue < 0) hue += 360;
                if (hue >= 15 && hue < 45 && mx < 150) n[11]++;
                else n[hue < 15 || hue >= 345 ? 0 : hue < 42 ? 1 : hue < 68 ? 2 : hue < 160 ? 3 : hue < 195 ? 4 : hue < 255 ? 5 : hue < 290 ? 6 : 7]++;
            }
            int bits = 0x8000; for (int i = 0; i < n.Length; i++) if (n[i] > tot * .2) bits |= 1 << i;
            return (ushort)bits;
        }
        public static void Save(BitmapSource s, string path, int quality, Photo from, bool keepLocation)
        {
            BitmapEncoder enc; bool png = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            BitmapMetadata meta = null;
            if (png) enc = new PngBitmapEncoder();
            else
            {
                enc = new JpegBitmapEncoder { QualityLevel = quality };
                if (s.Format == PixelFormats.Pbgra32) s = OnWhite(s);
                if (from != null && Formats.IsJpeg(from.Path)) try
                    {
                        using (var ms = new MemoryStream(ReadAll(from.Path)))
                        {
                            var d = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                            meta = d.Frames[0].Metadata.Clone() as BitmapMetadata;
                            if (meta != null)
                            {
                                meta.SetQuery("/app1/ifd/{ushort=274}", (ushort)1);
                                if (!keepLocation && meta.ContainsQuery("/app1/ifd/gps")) meta.RemoveQuery("/app1/ifd/gps");
                                if (!keepLocation) foreach (var q in new[] { "/xmp/exif:GPSLatitude", "/xmp/exif:GPSLongitude", "/xmp/exif:GPSAltitude" }) if (meta.ContainsQuery(q)) meta.RemoveQuery(q);
                                meta.Freeze();
                            }
                        }
                    }
                    catch { meta = null; }
            }
            string tmp = path + ".part";
            try
            {
                try { Write(enc, s, meta, tmp); }
                catch (Exception) { if (meta == null) throw; Write(new JpegBitmapEncoder { QualityLevel = quality }, s, null, tmp); }
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        static void Write(BitmapEncoder enc, BitmapSource s, BitmapMetadata meta, string path)
        {
            enc.Frames.Add(meta == null ? BitmapFrame.Create(s) : BitmapFrame.Create(s, null, meta, null));
            using (var f = new FileStream(path, FileMode.Create)) enc.Save(f);
        }
        public static BitmapSource OnWhite(BitmapSource s)
        {
            int w = s.PixelWidth, h = s.PixelHeight; var px = new int[w * h]; s.CopyPixels(px, w * 4, 0);
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i], k = 255 - (c >> 24 & 255);
                if (k != 0) px[i] = Math.Min(255, (c >> 16 & 255) + k) << 16 | Math.Min(255, (c >> 8 & 255) + k) << 8 | Math.Min(255, (c & 255) + k);
            }
            return Make(px, w, h, PixelFormats.Bgr32);
        }
        public static BitmapSource Shrink(BitmapSource s, int box)
        {
            double k = (double)box / Math.Max(s.PixelWidth, s.PixelHeight); if (k >= 1) return s;
            return Flatten(new TransformedBitmap(s, new ScaleTransform(k, k)), false);
        }
    }

    /// <summary>Applies an Edit. Every stage runs across all cores, so sliders stay live.</summary>
    static unsafe class Engine
    {
        public static readonly string[] Filters = { "", "Vivid", "Golden", "Nordic", "Cinema", "Matte", "Sixties", "Lomo", "Cross", "Sepia", "Mono", "Noir", "Invert" };

        public static BitmapSource Apply(BitmapSource s, Edit e)
        {
            int w = s.PixelWidth, h = s.PixelHeight; var px = new int[w * h]; s.CopyPixels(px, w * 4, 0);
            bool alpha = s.Format == PixelFormats.Pbgra32;
            if (e.HasGeometry) px = Geometry(px, ref w, ref h, e);
            if (e.HasTone) Tone(px, w, h, e);
            return Decoder.Make(px, w, h, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32);
        }

        static int[] Geometry(int[] src, ref int w, ref int h, Edit e)
        {
            int sw = w, sh = h; double rw = e.Rot % 2 == 1 ? sh : sw, rh = e.Rot % 2 == 1 ? sw : sh;
            int ow = sw, oh = sh; e.OutSize(ref ow, ref oh);
            double a = e.Angle * Math.PI / 180, cs = Math.Cos(a), sn = Math.Sin(a);
            double z = Math.Max(Math.Abs(cs) + rh / rw * Math.Abs(sn), Math.Abs(cs) + rw / rh * Math.Abs(sn));
            double ox = Math.Round(e.CX * rw), oy = Math.Round(e.CY * rh);
            // out pixel -> source pixel is affine; sample three points to get its matrix
            Func<double, double, Point> map = (u, v) =>
            {
                double dx = ox + u - rw / 2, dy = oy + v - rh / 2;
                double X = (dx * cs + dy * sn) / z + rw / 2, Y = (-dx * sn + dy * cs) / z + rh / 2, x, y;
                switch (e.Rot) { case 1: x = Y; y = sh - X; break; case 2: x = sw - X; y = sh - Y; break; case 3: x = sw - Y; y = X; break; default: x = X; y = Y; break; }
                return new Point(e.Flip ? sw - x : x, y);
            };
            Point p0 = map(.5, .5), pu = map(1.5, .5), pv = map(.5, 1.5);
            double ux = pu.X - p0.X, uy = pu.Y - p0.Y, vx = pv.X - p0.X, vy = pv.Y - p0.Y;
            var dst = new int[ow * oh]; bool smooth = e.Angle != 0;
            Parallel.For(0, oh, yy =>
            {
                fixed (int* S = src) fixed (int* D = dst)
                {
                    int* d = D + yy * ow; double x = p0.X + vx * yy, y = p0.Y + vy * yy;
                    if (!smooth)
                    {
                        for (int i = 0; i < ow; i++, x += ux, y += uy)
                        {
                            int ix = (int)x, iy = (int)y; if (ix < 0) ix = 0; else if (ix >= sw) ix = sw - 1; if (iy < 0) iy = 0; else if (iy >= sh) iy = sh - 1;
                            d[i] = S[iy * sw + ix];
                        }
                        return;
                    }
                    for (int i = 0; i < ow; i++, x += ux, y += uy)
                    {
                        double fx = x - .5, fy = y - .5; int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
                        int tx = (int)((fx - ix) * 256), ty = (int)((fy - iy) * 256);
                        int x0 = Clamp(ix, sw), x1 = Clamp(ix + 1, sw), y0 = Clamp(iy, sh) * sw, y1 = Clamp(iy + 1, sh) * sw;
                        uint A = (uint)S[y0 + x0], B = (uint)S[y0 + x1], C = (uint)S[y1 + x0], E = (uint)S[y1 + x1];
                        d[i] = (int)Mix(Mix(A, B, (uint)tx), Mix(C, E, (uint)tx), (uint)ty);
                    }
                }
            });
            w = ow; h = oh; return dst;
        }
        static int Clamp(int v, int n) { return v < 0 ? 0 : v >= n ? n - 1 : v; }
        static uint Mix(uint a, uint b, uint t)
        {
            uint rb = ((a & 0xFF00FF) * (256 - t) + (b & 0xFF00FF) * t) >> 8 & 0xFF00FF;
            uint ag = ((a >> 8 & 0xFF00FF) * (256 - t) + (b >> 8 & 0xFF00FF) * t) & 0xFF00FF00; return rb | ag;
        }

        static float[] Curve(Edit e, int ch)
        {
            var t = new float[256];
            double g = Math.Pow(2, e.Exposure * 2), wb = ch == 0 ? 1 + .25 * e.Temp + .06 * e.Tint : ch == 1 ? 1 - .2 * e.Tint : 1 - .25 * e.Temp + .06 * e.Tint;
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0;
                v = Math.Max(0, Math.Min(1, (v - e.Lo[ch]) / Math.Max(.05, e.Hi[ch] - e.Lo[ch])));
                v = v * g / (1 + v * (g - 1));              // exposure with a soft shoulder: white stays white
                v += e.Shadows * .9 * v * (1 - v) * (1 - v) + (e.Shadows > 0 ? e.Shadows * .5 * v * Math.Pow(1 - v, 4) : 0);
                v += e.Highlights * .9 * v * v * (1 - v);
                v = e.Contrast >= 0 ? v + (v * v * (3 - 2 * v) - v) * e.Contrast * 1.3 : .5 + (v - .5) * (1 + e.Contrast * .7);
                v *= wb;
                if (e.Fade != 0) v = v * (1 - .3 * e.Fade) + .17 * e.Fade;
                t[i] = (float)(Math.Max(0, Math.Min(1, v)) * 255);
            }
            return t;
        }
        static float SCurve(float v) { v = v < 0 ? 0 : v > 255 ? 1 : v / 255f; return v * v * (3 - 2 * v) * 255f; }

        static void Tone(int[] px, int w, int h, Edit e)
        {
            float[] R = Curve(e, 0), G = Curve(e, 1), B = Curve(e, 2);
            float sat = (float)(1 + e.Sat), vib = (float)e.Vib, vig = (float)e.Vignette, grain = (float)e.Grain * 46, amt = (float)e.FilterAmt;
            int f = Array.IndexOf(Filters, e.Filter); if (f < 0) f = 0; if (f == 7) vig += .55f * amt;
            float cx = w / 2f, cy = h / 2f, inv = 1f / (cx * cx + cy * cy); int cell = Math.Max(1, Math.Max(w, h) / 1800);
            Parallel.For(0, h, y =>
            {
                fixed (int* P = px) fixed (float* lr = R) fixed (float* lg = G) fixed (float* lb = B)
                {
                    int* p = P + y * w;
                    for (int x = 0; x < w; x++)
                    {
                        int c = p[x]; float r = lr[c >> 16 & 255], g = lg[c >> 8 & 255], b = lb[c & 255];
                        float l = .299f * r + .587f * g + .114f * b;
                        if (sat != 1 || vib != 0)
                        {
                            float k = sat;
                            if (vib != 0) { float mx = r > g ? (r > b ? r : b) : (g > b ? g : b), mn = r < g ? (r < b ? r : b) : (g < b ? g : b); k *= 1 + vib * (1 - (mx - mn) / 255f); }
                            r = l + (r - l) * k; g = l + (g - l) * k; b = l + (b - l) * k;
                        }
                        if (f > 0)
                        {
                            float r0 = r, g0 = g, b0 = b, t; l = .299f * r + .587f * g + .114f * b;
                            switch (f)
                            {
                                case 1: r = l + (r - l) * 1.38f; g = l + (g - l) * 1.38f; b = l + (b - l) * 1.38f; r += (SCurve(r) - r) * .35f; g += (SCurve(g) - g) * .35f; b += (SCurve(b) - b) * .35f; break;
                                case 2: r = r * 1.07f + 8; g = g * 1.01f + 3; b *= .8f; break;
                                case 3: r *= .88f; g = g * .98f + 4; b = b * 1.04f + 14; r = l + (r - l) * .85f; break;
                                case 4: t = l / 255f - .5f; r = SCurve(r) * .5f + r * .5f + t * 34; g = SCurve(g) * .5f + g * .5f + 2; b = SCurve(b) * .5f + b * .5f - t * 38; break;
                                case 5: r = (l + (r - l) * .78f) * .8f + 36; g = (l + (g - l) * .78f) * .8f + 34; b = (l + (b - l) * .78f) * .8f + 36; break;
                                case 6: r = r * .88f + 34; g = g * .84f + 22; b = b * .64f + 38; break;
                                case 7: r = SCurve(l + (r - l) * 1.3f); g = SCurve(l + (g - l) * 1.3f); b = SCurve(l + (b - l) * 1.3f); break;
                                case 8: r = SCurve(r); g = SCurve(g) * .97f + 8; b = b * .68f + 40; break;
                                case 9: r = l * .92f + 32; g = l * .86f + 14; b = l * .72f; break;
                                case 10: r = g = b = l; break;
                                case 11: r = g = b = SCurve(SCurve(l)) * .96f; break;
                                case 12: r = 255 - r; g = 255 - g; b = 255 - b; break;
                            }
                            if (amt != 1) { r = r0 + (r - r0) * amt; g = g0 + (g - g0) * amt; b = b0 + (b - b0) * amt; }
                        }
                        if (vig != 0)
                        {
                            float dx = x - cx, dy = y - cy, d = (dx * dx + dy * dy) * inv; d = d * d * (3 - 2 * d);
                            if (vig > 0) { float k = 1 - d * vig * .85f; r *= k; g *= k; b *= k; } else { float k = -d * vig * .8f; r += (255 - r) * k; g += (255 - g) * k; b += (255 - b) * k; }
                        }
                        if (grain != 0)
                        {
                            uint n = (uint)(x / cell) * 374761393u + (uint)(y / cell) * 668265263u; n = (n ^ n >> 13) * 1274126177u; n ^= n >> 16;
                            float q = ((n & 255) - 127.5f) / 255f * grain; r += q; g += q; b += q;
                        }
                        int ir = (int)(r + .5f), ig = (int)(g + .5f), ib = (int)(b + .5f);
                        if ((uint)ir > 255) ir = ir < 0 ? 0 : 255; if ((uint)ig > 255) ig = ig < 0 ? 0 : 255; if ((uint)ib > 255) ib = ib < 0 ? 0 : 255;
                        p[x] = c & unchecked((int)0xFF000000) | ir << 16 | ig << 8 | ib;
                    }
                }
            });
            if (e.Sharp != 0) Combine(px, Blur(px, w, h, Math.Max(1, Math.Max(w, h) / 1100)), (float)e.Sharp * 1.6f, false);
            if (e.Soft != 0) Combine(px, Blur(px, w, h, Math.Max(2, Math.Max(w, h) / 70)), (float)e.Soft, true);
        }
        static void Combine(int[] px, int[] bl, float k, bool soft)
        {
            Parallel.For(0, (px.Length + 65535) / 65536, n =>
            {
                for (int i = n * 65536, z = Math.Min(px.Length, i + 65536); i < z; i++)
                {
                    int a = px[i], b = bl[i], o = a & unchecked((int)0xFF000000);
                    for (int s = 0; s < 24; s += 8)
                    {
                        float v = a >> s & 255, q = b >> s & 255;
                        v = soft ? v + (255 - (255 - v) * (255 - q) / 255f - v) * k * .7f + (q - v) * k * .3f : v + (v - q) * k;
                        o |= (v < 0 ? 0 : v > 255 ? 255 : (int)v) << s;
                    }
                    px[i] = o;
                }
            });
        }
        static int[] Blur(int[] src, int w, int h, int r)
        {
            var a = new int[src.Length]; var b = new int[src.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                var s = pass == 0 ? src : b;
                Parallel.For(0, h, y => Line(s, a, y * w, 1, w, r));
                var bb = b; Parallel.For(0, w, x => Line(a, bb, x, w, h, r));
            }
            return b;
        }
        static void Line(int[] s, int[] d, int o, int step, int n, int r)
        {
            int R = 0, G = 0, B = 0, k = 2 * r + 1;
            for (int i = -r; i <= r; i++) { int c = s[o + Clamp(i, n) * step]; R += c >> 16 & 255; G += c >> 8 & 255; B += c & 255; }
            for (int i = 0; i < n; i++)
            {
                d[o + i * step] = R / k << 16 | G / k << 8 | B / k;
                int p = s[o + Clamp(i + r + 1, n) * step], q = s[o + Clamp(i - r, n) * step];
                R += (p >> 16 & 255) - (q >> 16 & 255); G += (p >> 8 & 255) - (q >> 8 & 255); B += (p & 255) - (q & 255);
            }
        }

        public static int[][] Histogram(BitmapSource s)
        {
            int w = s.PixelWidth, h = s.PixelHeight; var px = new int[w * h]; s.CopyPixels(px, w * 4, 0);
            var o = new[] { new int[256], new int[256], new int[256] }; int step = Math.Max(1, px.Length / 300000);
            for (int i = 0; i < px.Length; i += step) { int c = px[i]; o[0][c >> 16 & 255]++; o[1][c >> 8 & 255]++; o[2][c & 255]++; }
            return o;
        }
        /// <summary>The "I'm feeling lucky" family: stretch levels, remove casts, lift dark pictures.</summary>
        public static void Auto(BitmapSource original, Edit e, bool contrast, bool color)
        {
            var H = Histogram(original); double[] lo = new double[3], hi = new double[3]; double n = H[0].Sum();
            for (int c = 0; c < 3; c++)
            {
                double t = 0; int i = 0; while (i < 255 && (t += H[c][i]) < n * .004) i++; lo[c] = Math.Min(.28, i / 255.0);
                t = 0; i = 255; while (i > 0 && (t += H[c][i]) < n * .004) i--; hi[c] = Math.Max(.55, i / 255.0);
            }
            double ml = lo.Min(), mh = hi.Max(), al = lo.Average(), ah = hi.Average();
            for (int c = 0; c < 3; c++)
            {
                e.Lo[c] = color ? (contrast ? lo[c] * .6 + ml * .4 : Math.Max(0, (lo[c] - al) * .8)) : ml;
                e.Hi[c] = color ? (contrast ? hi[c] * .6 + mh * .4 : Math.Min(1, 1 + (hi[c] - ah) * .8)) : mh;
            }
            if (contrast && color)
            {
                double t = 0; int i = 0; while (i < 255 && (t += H[1][i]) < n * .5) i++;
                e.Shadows = Math.Max(0, Math.Min(.6, (.36 - i / 255.0) * 1.6)); e.Vib = .12;
            }
        }
    }

    /// <summary>Two-level thumbnail cache: an append-only pack file on disk and a byte-capped LRU in memory.</summary>
    static class Thumbs
    {
        public const int Size = 320;
        sealed class Entry { public BitmapSource Bmp; public ulong Key; public long Used, Born; public int Bytes; }
        static readonly object L = new object();
        static readonly Dictionary<Photo, Entry> mem = new Dictionary<Photo, Entry>();
        static readonly HashSet<Photo> busy = new HashSet<Photo>();
        static readonly Dictionary<Photo, ulong> failed = new Dictionary<Photo, ulong>();
        static readonly IList<Photo>[] want = { new Photo[0], new Photo[0], new Photo[0] };
        static readonly int[] pos = new int[3];
        static long bytes, tick; const long Cap = 300L << 20;
        public static event Action Ready; static int posted;
        public static int Pending { get { lock (L) return Math.Max(0, want[2].Count - pos[2]); } }
        public static int Generated;

        static FileStream data, index; static readonly object D = new object();
        static Dictionary<ulong, long> where = new Dictionary<ulong, long>(); // key -> offset<<24 | length

        public static void Start(string dir)
        {
            Open(dir);
            int n = Math.Max(2, Math.Min(10, Environment.ProcessorCount - 2));
            for (int i = 0; i < n; i++)
            {
                int id = i; new Thread(() => Work(id)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "thumb" + i }.Start();
            }
        }
        static void Open(string dir)
        {
            string dp = Path.Combine(dir, "thumbs.dat"), ip = Path.Combine(dir, "thumbs.idx");
            try
            {
                if (File.Exists(dp) && new FileInfo(dp).Length > 3L << 30) { File.Delete(dp); File.Delete(ip); }
                data = new FileStream(dp, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 1);
                index = new FileStream(ip, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 4096);
                var b = new byte[index.Length / 16 * 16]; int t = 0, r; while (t < b.Length && (r = index.Read(b, t, b.Length - t)) > 0) t += r;
                long len = data.Length;
                for (int i = 0; i + 16 <= t; i += 16) { long v = BitConverter.ToInt64(b, i + 8); if ((v >> 24) + (v & 0xFFFFFF) <= len) where[BitConverter.ToUInt64(b, i)] = v; }
                index.SetLength(b.Length); index.Position = b.Length;
            }
            catch (IOException) { data = null; } // another copy owns the cache: run from memory
        }
        public static void Flush() { lock (D) if (data != null) { data.Flush(); index.Flush(); } }
        public static void Clear()
        {
            lock (D) { where.Clear(); if (data != null) { data.SetLength(0); index.SetLength(0); } }
            lock (L) { mem.Clear(); bytes = 0; failed.Clear(); pos[0] = pos[1] = pos[2] = 0; Monitor.PulseAll(L); }
        }
        public static long DiskBytes { get { lock (D) return data == null ? 0 : data.Length; } }
        static bool OnDisk(ulong k) { lock (D) return where.ContainsKey(k); }
        static byte[] ReadDisk(ulong k)
        {
            lock (D)
            {
                long v; if (data == null || !where.TryGetValue(k, out v)) return null;
                var b = new byte[v & 0xFFFFFF]; data.Position = v >> 24; int t = 0, r; while (t < b.Length && (r = data.Read(b, t, b.Length - t)) > 0) t += r; return t == b.Length ? b : null;
            }
        }
        static void WriteDisk(ulong k, byte[] b)
        {
            lock (D)
            {
                if (data == null) return;
                try
                {
                    long at = data.Length; data.Position = at; data.Write(b, 0, b.Length); long v = at << 24 | (long)b.Length; where[k] = v;
                    index.Write(BitConverter.GetBytes(k), 0, 8); index.Write(BitConverter.GetBytes(v), 0, 8);
                }
                catch (IOException) { }
            }
        }

        /// <summary>Returns a thumbnail if it is in memory. A stale one (pre-edit) is returned while the new one renders.</summary>
        public static BitmapSource Peek(Photo p, out double age)
        {
            lock (L)
            {
                Entry e; age = 1; if (!mem.TryGetValue(p, out e)) return null;
                e.Used = ++tick; age = (Environment.TickCount - e.Born) / 1000.0; return e.Bmp;
            }
        }
        /// <summary>Replaces a channel's wish list: 0 filmstrip, 1 grid, 2 background. Anything scrolled past is forgotten.</summary>
        public static void Want(int ch, IList<Photo> list) { lock (L) { want[ch] = list; pos[ch] = 0; Monitor.PulseAll(L); } }

        static Photo Next(int id, out int ch)
        {
            for (ch = 0; ch < 3; ch++)
            {
                if (ch == 2 && id > 2) break;
                var l = want[ch];
                while (pos[ch] < l.Count)
                {
                    var p = l[pos[ch]++]; Entry e; ulong bad;
                    if (busy.Contains(p) || (failed.TryGetValue(p, out bad) && bad == p.Key)) continue;
                    if (ch < 2) { if (mem.TryGetValue(p, out e) && e.Key == p.Key) continue; }
                    else if (p.Cloud || OnDisk(p.Key)) continue;
                    busy.Add(p); return p;
                }
            }
            return null;
        }
        static void Work(int id)
        {
            for (; ; )
            {
                Photo p; int ch;
                lock (L) { while ((p = Next(id, out ch)) == null) Monitor.Wait(L); }
                BitmapSource b = null; ulong key = p.Key;
                try { b = Load(p, ref key, ch == 2); } catch { }
                lock (L)
                {
                    busy.Remove(p);
                    if (b == null) failed[p] = key;
                    else if (ch < 2)
                    {
                        Entry old; bool had = mem.TryGetValue(p, out old); if (had) bytes -= old.Bytes;
                        var e = new Entry { Bmp = b, Key = key, Used = ++tick, Born = had ? 0 : Environment.TickCount, Bytes = b.PixelWidth * b.PixelHeight * 4 };
                        mem[p] = e; bytes += e.Bytes;
                        if (bytes > Cap) foreach (var kv in mem.OrderBy(q => q.Value.Used).Take(mem.Count / 5).ToList()) { bytes -= kv.Value.Bytes; mem.Remove(kv.Key); }
                    }
                }
                if (ch < 2) Notify(); else Thread.Sleep(1);
            }
        }
        static void Notify()
        {
            var app = Application.Current; if (app == null || Interlocked.Exchange(ref posted, 1) == 1) return;
            app.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => { posted = 0; if (Ready != null) Ready(); }));
        }
        static BitmapSource Load(Photo p, ref ulong key, bool background)
        {
            var b = ReadDisk(key);
            if (b != null) try
            {
                var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.StreamSource = new MemoryStream(b, false); bi.EndInit();
                var f = Decoder.Flatten(bi, true); Fix(p, f); return f;
            }
            catch (Exception x) { Lib.Note("cached thumbnail", x); } // damaged entry: fall through and render it again
            var s = Decoder.Render(p, Size, p.Edit); if (s == null) return null;
            if (s.Format == PixelFormats.Pbgra32) s = Decoder.OnWhite(s);
            s = Decoder.Shrink(s, Size); Fix(p, s); Interlocked.Increment(ref Generated);
            var enc = new JpegBitmapEncoder { QualityLevel = 82 }; enc.Frames.Add(BitmapFrame.Create(s));
            using (var ms = new MemoryStream()) { enc.Save(ms); if (!p.Cloud || p.Video) WriteDisk(p.Key, ms.ToArray()); }
            key = p.Key; return s;
        }
        static void Fix(Photo p, BitmapSource s)
        {
            if (p.Colors == 0) p.Colors = Decoder.Classify(s);
            if (p.W <= 0 && p.Edit == null) { p.W = s.PixelWidth * 4; p.H = s.PixelHeight * 4; Lib.Dirty = true; }
        }
    }

    /// <summary>Screen-size and full-size frames for the viewer, with neighbours decoded ahead of time.</summary>
    static class Frames
    {
        public sealed class Req { public Photo P; public int Box; public ulong Key; }
        sealed class Item { public Photo P; public int Box; public ulong Key; public BitmapSource Bmp; }
        static readonly object L = new object(); static readonly List<Item> cache = new List<Item>(); static readonly List<Req> want = new List<Req>(), busy = new List<Req>();
        static bool started; public static event Action<Photo> Ready;

        public static void Want(IEnumerable<Req> reqs)
        {
            lock (L)
            {
                want.Clear(); want.AddRange(reqs); foreach (var r in want) r.Key = r.P.Key;
                cache.RemoveAll(c => !want.Any(r => r.P == c.P));
                if (!started) { started = true; for (int i = 0; i < 3; i++) new Thread(Work) { IsBackground = true, Name = "frame" + i }.Start(); }
                Monitor.PulseAll(L);
            }
        }
        public static BitmapSource Get(Photo p, int minBox, out bool enough)
        {
            lock (L)
            {
                var best = cache.Where(c => c.P == p && c.Key == p.Key && c.Bmp != null).OrderByDescending(c => c.Box == 0 ? int.MaxValue : c.Box).FirstOrDefault();
                enough = best != null && (best.Box == 0 || (minBox > 0 && best.Box >= minBox)); return best == null ? null : best.Bmp;
            }
        }
        public static bool Failed(Photo p) { lock (L) return cache.Any(c => c.P == p && c.Key == p.Key && c.Bmp == null); }
        static void Work()
        {
            for (; ; )
            {
                Req r;
                lock (L)
                {
                    for (; ; )
                    {
                        r = want.FirstOrDefault(q => !busy.Any(b => b.P == q.P && b.Box == q.Box && b.Key == q.Key) && !cache.Any(c => c.P == q.P && c.Key == q.Key && (c.Box == 0 || (q.Box > 0 && c.Box >= q.Box))));
                        if (r != null) break; Monitor.Wait(L);
                    }
                    busy.Add(r);
                }
                BitmapSource s = null;
                try { s = Decoder.Render(r.P, r.Box, r.P.Edit); } catch { }
                lock (L)
                {
                    busy.Remove(r); cache.RemoveAll(c => c.P == r.P && c.Key != r.Key);
                    if (want.Any(q => q.P == r.P)) cache.Add(new Item { P = r.P, Box = r.Box, Key = r.Key, Bmp = s });
                }
                var app = Application.Current; var p = r.P;
                if (app != null) app.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => { if (Ready != null) Ready(p); }));
            }
        }
    }

    /// <summary>Composes GIF frames (offsets, disposal, delays) into ready-to-show bitmaps.</summary>
    static class Gif
    {
        public static List<KeyValuePair<BitmapSource, int>> Load(string path)
        {
            var o = new List<KeyValuePair<BitmapSource, int>>();
            var d = new GifBitmapDecoder(new MemoryStream(Decoder.ReadAll(path)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (d.Frames.Count < 2) return o;
            int W = Q(d.Metadata, "/logscrdesc/Width", d.Frames[0].PixelWidth), H = Q(d.Metadata, "/logscrdesc/Height", d.Frames[0].PixelHeight);
            if ((long)W * H * 4 * d.Frames.Count > 700L << 20) return o;
            var canvas = new int[W * H];
            foreach (var f in d.Frames)
            {
                var m = f.Metadata; int x0 = Q(m, "/imgdesc/Left", 0), y0 = Q(m, "/imgdesc/Top", 0), delay = Q(m, "/grctlext/Delay", 10) * 10, disp = Q(m, "/grctlext/Disposal", 0);
                var s = new FormatConvertedBitmap(f, PixelFormats.Pbgra32, null, 0); int w = s.PixelWidth, h = s.PixelHeight; var px = new int[w * h]; s.CopyPixels(px, w * 4, 0);
                var before = disp == 3 ? (int[])canvas.Clone() : null;
                for (int y = 0; y < h && y + y0 < H; y++) for (int x = 0; x < w && x + x0 < W; x++) { int c = px[y * w + x]; if ((c >> 24 & 255) > 127) canvas[(y + y0) * W + x + x0] = c; }
                o.Add(new KeyValuePair<BitmapSource, int>(Decoder.Make((int[])canvas.Clone(), W, H, PixelFormats.Pbgra32), delay < 20 ? 100 : delay));
                if (disp == 3) canvas = before;
                else if (disp == 2) for (int y = 0; y < h && y + y0 < H; y++) for (int x = 0; x < w && x + x0 < W; x++) canvas[(y + y0) * W + x + x0] = 0;
            }
            return o;
        }
        static int Q(ImageMetadata m, string q, int def)
        {
            try { var v = ((BitmapMetadata)m).GetQuery(q); return v == null ? def : Convert.ToInt32(v); } catch { return def; }
        }
    }
}
