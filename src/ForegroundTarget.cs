using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

/// <summary>
/// Remembers the last non-QuickView foreground window and restores it before
/// injecting keys. Showing the keyboard or clicking the Actions flyout can
/// activate QuickView even with WS_EX_NOACTIVATE; SendInput then misses PotPlayer.
/// </summary>
internal static class ForegroundTarget
{
    private static IntPtr _lastExternal;
    private static uint _ourPid;

    public static void Poll()
    {
        IntPtr fg = GetForegroundWindow();
        if (IsExternal(fg))
            _lastExternal = fg;
    }

    public static void RestoreIfWeAreForeground()
    {
        Poll();
        IntPtr fg = GetForegroundWindow();
        if (IsExternal(fg))
            return;
        IntPtr target = _lastExternal;
        if (!IsExternal(target) || !IsWindow(target) || !IsWindowVisible(target))
            return;
        ForceForeground(target);
    }

    private static bool IsExternal(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        uint pid;
        GetWindowThreadProcessId(hwnd, out pid);
        if (_ourPid == 0)
            _ourPid = (uint)Process.GetCurrentProcess().Id;
        return pid != 0 && pid != _ourPid;
    }

    private static void ForceForeground(IntPtr target)
    {
        if (SetForegroundWindow(target))
            return;

        IntPtr fg = GetForegroundWindow();
        uint fgPid;
        uint targetPid;
        uint fgThread = GetWindowThreadProcessId(fg, out fgPid);
        uint targetThread = GetWindowThreadProcessId(target, out targetPid);
        uint thisThread = GetCurrentThreadId();
        bool attachedFg = false;
        bool attachedTarget = false;
        try
        {
            if (fgThread != 0 && fgThread != thisThread)
                attachedFg = AttachThreadInput(thisThread, fgThread, true);
            if (targetThread != 0 && targetThread != thisThread && targetThread != fgThread)
                attachedTarget = AttachThreadInput(thisThread, targetThread, true);
            BringWindowToTop(target);
            SetForegroundWindow(target);
        }
        finally
        {
            if (attachedTarget)
                AttachThreadInput(thisThread, targetThread, false);
            if (attachedFg)
                AttachThreadInput(thisThread, fgThread, false);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
