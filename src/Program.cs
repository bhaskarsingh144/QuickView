using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    private const string ShortcutName = "QuickView.lnk";

    [DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [STAThread]
    private static void Main(string[] args)
    {
        try
        {
            // Per-monitor V2: draw at native pixels so 4K text stays sharp.
            SetProcessDpiAwarenessContext(new IntPtr(-4));
        }
        catch
        {
        }
        WaitForRelaunch(args);
        bool created;
        Mutex mutex = new Mutex(true, @"Local\QuickView", out created);
        if (!created)
        {
            for (int i = 0; i < 25 && !created; i++)
            {
                Thread.Sleep(100);
                try { mutex.Dispose(); } catch { }
                mutex = new Mutex(true, @"Local\QuickView", out created);
            }
        }
        using (mutex)
        {
            if (!created)
                return;
            EnsureStartup();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new PanelForm());
        }
    }

    private static void WaitForRelaunch(string[] args)
    {
        int pid = 0;
        string[] all = args;
        if (all == null || all.Length == 0)
            all = Environment.GetCommandLineArgs();
        if (all != null)
        {
            for (int i = 0; i < all.Length - 1; i++)
            {
                if (string.Equals(all[i], "--wait-pid", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(all[i + 1], out pid);
                    break;
                }
            }
        }
        if (pid <= 0)
            return;
        try
        {
            Process p = Process.GetProcessById(pid);
            p.WaitForExit(8000);
        }
        catch { }
    }

    private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
    {
        LogCrash(e.Exception);
    }

    private static void OnUnhandled(object sender, UnhandledExceptionEventArgs e)
    {
        LogCrash(e.ExceptionObject as Exception);
    }

    internal static void LogCrash(Exception ex)
    {
        try
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            if (string.IsNullOrEmpty(dir))
                return;
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + (ex == null ? "unknown" : ex.ToString()) + Environment.NewLine;
            File.AppendAllText(Path.Combine(dir, "quickview.log"), line);
        }
        catch
        {
        }
    }

    private static void EnsureStartup()
    {
        try
        {
            string exe = Application.ExecutablePath;
            if (string.IsNullOrEmpty(exe))
                return;
            string startupDir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            string shortcut = Path.Combine(startupDir, ShortcutName);
            string prefDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickView");
            string pref = Path.Combine(prefDir, "startup.txt");
            string choice = ReadChoice(pref);
            bool exists = File.Exists(shortcut);
            if (choice == "off")
                return;
            if (choice == "on")
            {
                if (!exists)
                    CreateShortcut(shortcut, exe);
                return;
            }
            if (exists)
            {
                Directory.CreateDirectory(prefDir);
                File.WriteAllText(pref, "on");
                return;
            }
            Directory.CreateDirectory(prefDir);
            File.WriteAllText(pref, "off");
        }
        catch
        {
        }
    }

    private static string ReadChoice(string pref)
    {
        try
        {
            if (!File.Exists(pref))
                return "";
            string text = File.ReadAllText(pref).Trim().ToLowerInvariant();
            if (text == "on" || text == "off")
                return text;
        }
        catch
        {
        }
        return "";
    }

    private static void CreateShortcut(string lnk, string exe)
    {
        string dir = Path.GetDirectoryName(exe) ?? "";
        ShellLinkWriter.Save(lnk, exe, dir, "QuickView");
    }

    /// <summary>Write startup.txt on and create the Startup shortcut.</summary>
    public static void EnableStartWithWindows()
    {
        try
        {
            string exe = Application.ExecutablePath;
            if (string.IsNullOrEmpty(exe))
                return;
            string prefDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickView");
            Directory.CreateDirectory(prefDir);
            File.WriteAllText(Path.Combine(prefDir, "startup.txt"), "on");
            string shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), ShortcutName);
            CreateShortcut(shortcut, exe);
        }
        catch { }
    }
}

internal static class ShellLinkWriter
{
    public static void Save(string lnk, string exe, string dir, string description)
    {
        IShellLinkW link = (IShellLinkW)new CShellLink();
        link.SetPath(exe);
        link.SetWorkingDirectory(dir ?? "");
        link.SetDescription(description ?? "");
        link.SetShowCmd(1);
        IPersistFile file = (IPersistFile)link;
        file.Save(lnk, true);
        Marshal.ReleaseComObject(link);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class CShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }
}
