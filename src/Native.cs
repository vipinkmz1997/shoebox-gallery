using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shoebox
{
    /// <summary>All Win32 / shell interop lives here.</summary>
    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct FindData
        {
            public uint Attributes;
            public uint CreateLo, CreateHi, AccessLo, AccessHi, WriteLo, WriteHi;
            public uint SizeHi, SizeLo, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
            public long Size { get { return ((long)SizeHi << 32) | SizeLo; } }
            public long WriteTicks { get { return DateTime.FromFileTimeUtc(((long)WriteHi << 32) | WriteLo).Ticks; } }
            public bool IsDir { get { return (Attributes & 0x10) != 0; } }
            /// <summary>Junctions and symlinks only; OneDrive folders are reparse points too and must be followed.</summary>
            public bool IsLink { get { return (Attributes & 0x400) != 0 && (Reserved0 == 0xA0000003 || Reserved0 == 0xA000000C); } }
            /// <summary>OneDrive-style placeholder: reading its bytes would trigger a download.</summary>
            public bool IsCloud { get { return (Attributes & (0x400000 | 0x40000 | 0x1000)) != 0; } }
        }
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileExW(string name, int level, out FindData data, int op, IntPtr filter, int flags);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool FindNextFileW(IntPtr h, out FindData data);
        [DllImport("kernel32")] static extern bool FindClose(IntPtr h);

        /// <summary>Lists a directory. Returns false when it could not be read.</summary>
        public static bool List(string dir, List<FindData> into)
        {
            string p = dir.TrimEnd('\\') + "\\*";
            if (p.Length > 240 && !p.StartsWith(@"\\")) p = @"\\?\" + p;
            FindData d;
            IntPtr h = FindFirstFileExW(p, 1, out d, 0, IntPtr.Zero, 2);
            if (h == new IntPtr(-1)) return Marshal.GetLastWin32Error() == 2;
            try
            {
                do { if (d.Name != "." && d.Name != "..") into.Add(d); } while (FindNextFileW(h, out d));
                return Marshal.GetLastWin32Error() == 18; // ERROR_NO_MORE_FILES
            }
            finally { FindClose(h); }
        }

        [DllImport("shlwapi", CharSet = CharSet.Unicode)] public static extern int StrCmpLogicalW(string a, string b);

        // ---- Recycle bin --------------------------------------------------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp
        {
            public IntPtr hwnd; public uint func; public string from; public string to; public ushort flags;
            public int aborted; public IntPtr map; public string title;
        }
        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileOp op);
        /// <summary>Moves files to the Recycle Bin; Windows itself asks if something cannot be recycled.</summary>
        public static void Recycle(IntPtr owner, IEnumerable<string> paths)
        {
            var op = new FileOp { hwnd = owner, func = 3, from = string.Join("\0", paths) + "\0\0", flags = 0x40 | 0x10 | 0x4000 };
            SHFileOperationW(ref op);
        }

        // ---- Shell thumbnails (video, RAW, HEIC, cloud files) ---------------
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);

        public static BitmapSource ShellThumb(string path, int px)
        {
            object o = null; IntPtr hbm = IntPtr.Zero;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out o);
                if (((IShellItemImageFactory)o).GetImage(new SIZE { cx = px, cy = px }, 8, out hbm) != 0 || hbm == IntPtr.Zero) return null;
                var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return Decoder.Flatten(src, true);
            }
            catch { return null; }
            finally { if (hbm != IntPtr.Zero) DeleteObject(hbm); if (o != null) Marshal.ReleaseComObject(o); }
        }

        // ---- Folder picker --------------------------------------------------
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogCom { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint c, IntPtr f); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i);
            void Advise(IntPtr e, out uint c); void Unadvise(uint c);
            void SetOptions(uint o); void GetOptions(out uint o);
            void SetDefaultFolder(IntPtr i); void SetFolder(IntPtr i); void GetFolder(out IntPtr i); void GetCurrentSelection(out IntPtr i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void GetResult(out IShellItem item);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr c, IntPtr b, IntPtr r, out IntPtr v); void GetParent(out IShellItem p);
            void GetDisplayName(uint n, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
        public static string PickFolder(Window owner, string title)
        {
            var d = (IFileDialog)new FileOpenDialogCom();
            uint opt; d.GetOptions(out opt); d.SetOptions(opt | 0x20 | 0x40); d.SetTitle(title);
            if (d.Show(owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle) != 0) return null;
            IShellItem it; d.GetResult(out it); string s; it.GetDisplayName(0x80058000, out s); return s;
        }

        // ---- Window dressing --------------------------------------------------
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        public static void Dress(Window w, bool dark, bool acrylic)
        {
            var h = new WindowInteropHelper(w).Handle; if (h == IntPtr.Zero) return;
            int v = dark ? 1 : 0; DwmSetWindowAttribute(h, 20, ref v, 4);
            v = 2; DwmSetWindowAttribute(h, 33, ref v, 4);
            if (acrylic)
            {
                HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
                v = 3; DwmSetWindowAttribute(h, 38, ref v, 4);
            }
        }
        public static bool HasBackdrop { get { return Environment.OSVersion.Version.Build >= 22621; } }

        [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("shell32")] public static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);
        [DllImport("kernel32")] public static extern uint SetThreadExecutionState(uint f);
    }
}
