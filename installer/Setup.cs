using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Shoebox Setup")]
[assembly: AssemblyProduct("Shoebox")]
[assembly: AssemblyVersion("1.0.0.0")]

/// <summary>Per-user installer, no administrator rights. The same file, copied as Uninstall.exe, removes the app.</summary>
static class Setup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Shoebox";
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Shoebox");
    static readonly string Exe = Path.Combine(Dir, "Shoebox.exe"), Un = Path.Combine(Dir, "Uninstall.exe");
    static string[] Links { get { return new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs }.Select(f => Path.Combine(Environment.GetFolderPath(f), "Shoebox.lnk")).ToArray(); } }

    [STAThread]
    static void Main(string[] a)
    {
        Application.EnableVisualStyles();
        try { if (a.Contains("--uninstall")) Uninstall(); else Install(); }
        catch (IOException x) { MessageBox.Show("Close Shoebox and try again.\n\n" + x.Message, "Shoebox", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        catch (Exception x) { MessageBox.Show(x.Message, "Shoebox", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
    static void Install()
    {
        if (MessageBox.Show("Install Shoebox for your Windows account?\n\n" + Dir, "Shoebox Setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        Directory.CreateDirectory(Dir);
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Shoebox.exe")) using (var f = File.Create(Exe)) s.CopyTo(f);
        File.Copy(Application.ExecutablePath, Un, true);
        dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var l in Links) { dynamic k = sh.CreateShortcut(l); k.TargetPath = Exe; k.WorkingDirectory = Dir; k.Save(); }
        using (var k = Registry.CurrentUser.CreateSubKey(Key))
        {
            k.SetValue("DisplayName", "Shoebox"); k.SetValue("DisplayVersion", "1.0.0"); k.SetValue("DisplayIcon", Exe); k.SetValue("InstallLocation", Dir);
            k.SetValue("UninstallString", "\"" + Un + "\" --uninstall"); k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024));
        }
        if (MessageBox.Show("Shoebox is installed. Open it now?", "Shoebox Setup", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes) Process.Start(Exe);
    }
    static void Uninstall()
    {
        if (MessageBox.Show("Remove Shoebox?\n\nYour photos, stars, albums and edits are kept.", "Shoebox", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        if (File.Exists(Exe)) File.Delete(Exe);
        foreach (var l in Links) if (File.Exists(l)) File.Delete(l);
        var cu = Registry.CurrentUser; cu.DeleteSubKeyTree(Key, false); cu.DeleteSubKeyTree(@"Software\Classes\Shoebox.Picture", false); cu.DeleteSubKeyTree(@"Software\Shoebox", false);
        using (var k = cu.OpenSubKey(@"Software\RegisteredApplications", true)) if (k != null) k.DeleteValue("Shoebox", false);
        MessageBox.Show("Shoebox was removed.", "Shoebox");
        // a running program cannot delete itself; rmdir without /s only removes the folder if it is empty
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del \"" + Un + "\" & rmdir \"" + Dir + "\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }
}
