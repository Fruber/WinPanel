using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WinPanel.Services;

/// <summary>Finestre e processi: programma in primo piano, ricerca dei processi, attivazione di finestre.</summary>
public static class WindowTools
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref uint size);

    const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>Nome del processo in primo piano, senza ".exe" (es. "chrome").</summary>
    public static string ForegroundProcess()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return "";
        GetWindowThreadProcessId(h, out var pid);
        var name = ProcessName(pid);
        // explorer.exe e' anche desktop e barra delle applicazioni: conta solo per le finestre di Esplora file
        if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase) && WindowClass(h) != "CabinetWClass")
            return "explorer-shell";
        return name;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    static string WindowClass(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Titolo della finestra in primo piano (per le app web, che hanno il processo del browser).</summary>
    public static string ForegroundTitle()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return "";
        var sb = new StringBuilder(512);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string ProcessName(uint pid)
    {
        var ph = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (ph == IntPtr.Zero) return "";
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            return QueryFullProcessImageName(ph, 0, sb, ref size) ? Path.GetFileNameWithoutExtension(sb.ToString()) : "";
        }
        finally { CloseHandle(ph); }
    }

    /// <summary>Nome di processo atteso per un eseguibile (calc.exe e simili hanno processi diversi: si usa il nome del file).</summary>
    public static string ProcessNameFor(string path) => Path.GetFileNameWithoutExtension(Environment.ExpandEnvironmentVariables(path));

    public static bool IsRunning(string name, Process[] snapshot) =>
        snapshot.Any(p => string.Equals(p.ProcessName, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Porta in primo piano la finestra principale di un processo; false se non ne ha.</summary>
    public static bool Focus(string name)
    {
        foreach (var p in Process.GetProcessesByName(name))
        {
            var h = p.MainWindowHandle;
            if (h == IntPtr.Zero) continue;
            if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
            // Windows blocca SetForegroundWindow dai processi in secondo piano: un Alt simulato lo sblocca
            keybd_event(0x12, 0, 0, UIntPtr.Zero);
            keybd_event(0x12, 0, 2, UIntPtr.Zero);
            SetForegroundWindow(h);
            return true;
        }
        return false;
    }

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    delegate bool EnumWindowsProc(IntPtr h, IntPtr l);

    /// <summary>Porta in primo piano la finestra visibile che soddisfa "match" (processo, titolo), preferendo quelle
    /// per cui "prefer" e' vero. Restituisce false se non ce n'e'.</summary>
    public static bool FocusWindow(Func<string, string, bool> match, Func<string, bool>? prefer = null)
    {
        IntPtr best = IntPtr.Zero;
        bool bestPreferred = false;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            var title = sb.ToString();
            if (title.Length == 0) return true;
            GetWindowThreadProcessId(h, out var pid);
            if (!match(ProcessName(pid), title)) return true;
            bool pref = prefer?.Invoke(title) ?? false;
            if (best == IntPtr.Zero || (pref && !bestPreferred)) { best = h; bestPreferred = pref; }
            return true;
        }, IntPtr.Zero);
        if (best == IntPtr.Zero) return false;
        if (IsIconic(best)) ShowWindow(best, 9);
        keybd_event(0x12, 0, 0, UIntPtr.Zero);   // Alt simulato: sblocca SetForegroundWindow
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
        SetForegroundWindow(best);
        return true;
    }

    public static void ForegroundCommand(string cmd)
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return;
        switch (cmd)
        {
            case "Close": PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero); break;
            case "Minimize": ShowWindow(h, 6); break;
            case "Maximize": ShowWindow(h, 3); break;
            case "Restore": ShowWindow(h, 9); break;
        }
    }
}
