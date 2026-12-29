using System;
using System.Collections.Generic;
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

    // ------------------------------------------------------------------ programmi gia' aperti

    /// <summary>Finestra visibile di primo livello: handle, processo, titolo, classe.</summary>
    public readonly record struct Win(IntPtr Handle, string Proc, string Title, string Class);

    /// <summary>Finestre visibili con titolo (una lettura per tutti i controlli dello stesso giro).</summary>
    public static List<Win> Snapshot()
    {
        var list = new List<Win>();
        var names = new Dictionary<uint, string>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, sb.Capacity);
            if (sb.Length == 0) return true;
            GetWindowThreadProcessId(h, out var pid);
            if (!names.TryGetValue(pid, out var proc)) names[pid] = proc = ProcessName(pid);
            list.Add(new Win(h, proc, sb.ToString(), WindowClass(h)));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    static readonly Dictionary<string, (string Target, string Args)> _lnk = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Destinazione e argomenti di un collegamento .lnk (letti una volta).</summary>
    static (string Target, string Args) ResolveLnk(string path)
    {
        lock (_lnk)
        {
            if (_lnk.TryGetValue(path, out var r)) return r;
            r = (path, "");
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                if (t != null)
                {
                    dynamic shell = Activator.CreateInstance(t)!;
                    dynamic sc = shell.CreateShortcut(path);
                    r = ((string)sc.TargetPath, (string)sc.Arguments);
                }
            }
            catch { }
            _lnk[path] = r;
            return r;
        }
    }

    /// <summary>Argomenti di un collegamento .lnk.</summary>
    public static string ShortcutArgs(string lnk) => ResolveLnk(lnk).Args;

    static bool Is(string a, params string[] names) => names.Any(n => a.Equals(n, StringComparison.OrdinalIgnoreCase));
    static bool Has(string a, params string[] parts) => parts.Any(n => a.Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Come riconoscere le finestre del programma avviato da "path" (eseguibile o collegamento).
    /// Non si guarda solo il nome del processo: Esplora file condivide explorer.exe con la barra delle applicazioni,
    /// la Calcolatrice e le app dello Store hanno processi diversi, il Prompt gira dentro Terminale e le app web
    /// (es. YouTube Music) hanno il processo del browser.</summary>
    public static Func<Win, bool> MatcherFor(string path)
    {
        path = Environment.ExpandEnvironmentVariables(path);
        var display = Path.GetFileNameWithoutExtension(path);
        var target = path;
        var args = "";
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) (target, args) = ResolveLnk(path);
        var exe = Path.GetFileNameWithoutExtension(target);

        // app web installate dal browser: processo del browser e titolo con il nome dell'app
        if (Has(args, "--app-id=", "--app=") || Is(exe, "chrome_proxy", "msedge_proxy"))
            return w => Is(w.Proc, "chrome", "msedge", "brave", "vivaldi") && Has(w.Title, display);

        switch (exe.ToLowerInvariant())
        {
            case "explorer":
                return w => Is(w.Proc, "explorer") && w.Class == "CabinetWClass";
            case "control":
                return w => Is(w.Proc, "explorer") && w.Class == "CabinetWClass" && Has(w.Title, "Pannello di controllo", "Control Panel");
            case "calc":
                return w => Is(w.Proc, "CalculatorApp", "ApplicationFrameHost") && Has(w.Title, "Calcolatrice", "Calculator");
            case "cmd":
                return w => (Is(w.Proc, "cmd", "conhost", "OpenConsole", "WindowsTerminal") || w.Class == "ConsoleWindowClass") &&
                            Has(w.Title, "cmd.exe", "Prompt dei comandi", "Command Prompt");
            case "powershell":
            case "pwsh":
                return w => (Is(w.Proc, exe, "conhost", "OpenConsole", "WindowsTerminal") || w.Class == "ConsoleWindowClass") &&
                            Has(w.Title, "PowerShell");
            case "wt":
                return w => Is(w.Proc, "WindowsTerminal");
            case "mspaint":
                return w => Is(w.Proc, "mspaint", "PaintApp") || (Is(w.Proc, "ApplicationFrameHost") && Has(w.Title, "Paint"));
            default:
                return w => Is(w.Proc, exe) && w.Class != "Shell_TrayWnd";
        }
    }

    /// <summary>Il programma ha una finestra aperta?</summary>
    public static bool IsAppOpen(string path, List<Win> snapshot)
    {
        var m = MatcherFor(path);
        return snapshot.Any(m);
    }

    /// <summary>Porta in primo piano una finestra del programma; false se non ne ha (allora va avviato).</summary>
    public static bool FocusApp(string path)
    {
        var m = MatcherFor(path);
        var w = Snapshot().FirstOrDefault(m);
        if (w.Handle == IntPtr.Zero) return false;
        if (IsIconic(w.Handle)) ShowWindow(w.Handle, 9);
        keybd_event(0x12, 0, 0, UIntPtr.Zero);   // Alt simulato: sblocca SetForegroundWindow
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
        SetForegroundWindow(w.Handle);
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
