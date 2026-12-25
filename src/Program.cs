using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("Shoebox")]
[assembly: AssemblyProduct("Shoebox")]
[assembly: AssemblyDescription("Fast photo viewer and library")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Shoebox
{
    static class Program
    {
        public static Rect? Placement; static MainWindow main; static bool started; static ImageSource logo;
        public static readonly DateTime Born = System.Diagnostics.Process.GetCurrentProcess().StartTime;

        [STAThread]
        static void Main(string[] args)
        {
            Lib.LoadSettings(); System.Runtime.ProfileOptimization.SetProfileRoot(Lib.DataDir); System.Runtime.ProfileOptimization.StartProfile("startup.jit");
            string id = "Shoebox." + Environment.UserName + "." + (uint)StableHash(Lib.DataDir.ToLowerInvariant()); bool first; string file = args.FirstOrDefault(a => !a.StartsWith("--")); if (file != null) file = Path.GetFullPath(file);
            using (var m = new Mutex(true, "Local\\" + id, out first))
            {
                if (!first && Send(id, file)) return;
                var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose }; app.DispatcherUnhandledException += (a, b) => { Lib.Log(b.Exception); b.Handled = true; }; AppDomain.CurrentDomain.UnhandledException += (a, b) => Lib.Log(b.ExceptionObject as Exception);
                T.Styles(); T.Apply(); Lib.Init(); Thumbs.Start(Lib.DataDir); Microsoft.Win32.SystemEvents.UserPreferenceChanged += (a, b) => { if (b.Category == Microsoft.Win32.UserPreferenceCategory.General && Lib.S.Theme == "system") app.Dispatcher.BeginInvoke(new Action(T.Apply)); };
                Listen(id, app);
#if TEST
                if (Test.Run(app, args)) { Lib.Close(); return; }
#endif
                app.Startup += (a, b) => Launch(file); app.Run(); Lib.Close();
            }
        }
        static int StableHash(string s) { unchecked { int h = 23; foreach (char c in s) h = h * 31 + c; return h; } }
        public static void Launch(string path)
        {
            if (path != null && Directory.Exists(path)) { SettingsDlg.Add(path); path = null; }
            if (path != null && File.Exists(path)) { var q = new QuickWindow(path); q.Show(); q.Activate(); } else ShowLibrary(null);
        }
        public static MainWindow ShowLibrary(string reveal)
        {
            if (!started) { started = true; Lib.Start(); }
            if (main == null) { main = new MainWindow(); main.Closed += (a, b) => main = null; if (reveal != null) main.Reveal(reveal); main.Show(); } else { if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate(); if (reveal != null) main.Reveal(reveal); } return main;
        }
        static bool Send(string id, string file)
        {
            try { using (var p = new NamedPipeClientStream(".", id, PipeDirection.Out)) { p.Connect(1500); Native.AllowSetForegroundWindow(-1); using (var w = new StreamWriter(p)) w.Write(file ?? ""); } return true; } catch { return false; }
        }
        static void Listen(string id, Application app)
        {
            new Thread(() => { for (; ; ) try { using (var p = Server(id)) { p.WaitForConnection(); string f = new StreamReader(p).ReadToEnd(); app.Dispatcher.BeginInvoke(new Action(() => Launch(f == "" ? null : f))); } } catch (Exception x) { Lib.Log(x); Thread.Sleep(1000); } }) { IsBackground = true, Name = "pipe" }.Start();
        }
        static NamedPipeServerStream Server(string id)
        {   // only this Windows account may talk to the running copy
            var s = new PipeSecurity(); s.AddAccessRule(new PipeAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            return new NamedPipeServerStream(id, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 0, s);
        }
        public static ImageSource Logo()
        {
            if (logo == null) using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png")) logo = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); return logo;
        }
    }
}
