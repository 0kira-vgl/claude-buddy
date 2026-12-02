using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace ClaudeBuddy;

/// Is Claude running? Claude Code's claude.exe and the Claude desktop app (also claude.exe) both count.
public static class Presence
{
    public static bool ClaudeRunning()
    {
        var found = Process.GetProcessesByName("claude");
        bool any = found.Length > 0;
        foreach (var p in found) p.Dispose();
        return any;
    }
}

/// Finds and brings forward the app running Claude: the Claude app, VS Code, Windows Terminal or a console.
public static class Host
{
    public static void Activate(string? sessionId)
    {
        var h = Find(sessionId);
        if (h != IntPtr.Zero) Focus(h);
    }

    /// The main window of the app hosting a session (from what the hook noted), or the likeliest one.
    public static IntPtr Find(string? sessionId)
    {
        var meta = sessionId == null ? Array.Empty<string>() : StatusModel.Meta(sessionId);
        string entry = meta.Length > 7 ? meta[7] : "", host = meta.Length > 8 ? meta[8] : "";
        string[] names = entry == "claude-desktop" ? new[] { "claude" }
            : host == "vscode" ? new[] { "Code", "Cursor", "Windsurf" }
            : host == "wt" ? new[] { "WindowsTerminal" }
            : new[] { "WindowsTerminal", "Code", "pwsh", "powershell", "cmd", "claude" };
        foreach (var name in names)
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    var h = p.MainWindowHandle;   // claude.exe has one only for the desktop app
                    if (h != IntPtr.Zero) return h;
                }
            }
        }
        return IntPtr.Zero;
    }

    public static void Focus(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
        SetForegroundWindow(h);
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
}
