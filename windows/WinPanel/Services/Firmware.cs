using System;
using WinPanel.Model;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WinPanel.Services;

/// <summary>Firmware del pannello: lettura di versione e progetto dal file .bin, ricerca della build piu' recente,
/// ricarica completa via USB con esptool (cancellazione della flash e scrittura di bootloader, partizioni e app).</summary>
public sealed class FirmwareImage
{
    public string Path { get; init; } = "";
    public string Version { get; init; } = "";
    public string Project { get; init; } = "";
    public DateTime Built { get; init; }
    public byte[] Data { get; init; } = Array.Empty<byte>();
    /// <summary>Cartella con flash_args, bootloader e tabella delle partizioni (per la ricarica completa), o null.</summary>
    public string? FlashArgsDir { get; init; }

    const uint AppDescMagic = 0xABCD5432;

    /// <summary>Legge l'immagine: intestazione ESP (24 byte) + primo segmento (8 byte) + esp_app_desc_t.</summary>
    public static FirmwareImage Load(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 32 + 256 || data[0] != 0xE9) throw new InvalidDataException(Loc.T("non è un firmware ESP32", "not an ESP32 firmware"));
        if (BitConverter.ToUInt32(data, 32) != AppDescMagic) throw new InvalidDataException(Loc.T("descrizione dell'applicazione assente", "application description missing"));
        string Str(int off, int len) => Encoding.ASCII.GetString(data, off, len).Split('\0')[0];
        var dir = System.IO.Path.GetDirectoryName(path)!;
        return new FirmwareImage
        {
            Path = path, Data = data,
            Version = Str(32 + 16, 32), Project = Str(32 + 48, 32),
            Built = File.GetLastWriteTime(path),
            FlashArgsDir = File.Exists(System.IO.Path.Combine(dir, "flash_args")) ? dir : null,
        };
    }

    /// <summary>Cartella del firmware compreso nell'app (accanto a WinPanel.exe).</summary>
    public static string BundledDir => System.IO.Path.Combine(AppContext.BaseDirectory, "firmware");

    public bool IsBundled => System.IO.Path.GetDirectoryName(Path)!.TrimEnd('\\')
        .Equals(BundledDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Firmware compreso nell'app; se manca (sviluppo senza firmware copiato) la build del sorgente.</summary>
    public static FirmwareImage? FindLatest()
    {
        var bundled = System.IO.Path.Combine(BundledDir, "winpanel.bin");
        if (File.Exists(bundled))
        {
            try { return Load(bundled); } catch { }
        }
        // durante lo sviluppo l'app gira da windows/WinPanel/bin/...: si risale fino alla cartella del progetto
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && d != null; i++, d = d.Parent)
        {
            var c = System.IO.Path.Combine(d.FullName, "firmware", "build", "winpanel.bin");
            if (!File.Exists(c)) continue;
            try { return Load(c); } catch { }
        }
        return null;
    }

    /// <summary>Confronto di versioni "1.2.3" (le parti non numeriche valgono 0).</summary>
    public static int Compare(string a, string b)
    {
        int[] P(string s) => s.Split('.', '-').Select(x => int.TryParse(x, out var n) ? n : 0).Concat(new[] { 0, 0, 0 }).Take(3).ToArray();
        var x = P(a); var y = P(b);
        for (int i = 0; i < 3; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]);
        return 0;
    }
}

public static class Flasher
{
    /// <summary>Comando per esptool: python dell'ambiente ESP-IDF, poi esptool.exe nel PATH. Null se non trovato.</summary>
    public static (string Exe, string Prefix)? FindEsptool()
    {
        // esptool.exe compreso nell'app (pacchetto creato con tools/package.ps1)
        var bundled = System.IO.Path.Combine(AppContext.BaseDirectory, "esptool", "esptool.exe");
        if (File.Exists(bundled)) return (bundled, "");
        var espressif = @"C:\Espressif\tools\python";
        if (Directory.Exists(espressif))
            foreach (var py in Directory.GetDirectories(espressif).OrderByDescending(x => x)
                         .Select(v => System.IO.Path.Combine(v, "venv", "Scripts", "python.exe")).Where(File.Exists))
                return (py, "-m esptool ");
        foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            try
            {
                var exe = System.IO.Path.Combine(p.Trim(), "esptool.exe");
                if (File.Exists(exe)) return (exe, "");
            }
            catch { }
        }
        return null;
    }

    /// <summary>Cancella tutta la flash e scrive il firmware completo (come "idf.py erase-flash flash").</summary>
    public static async Task<bool> EraseAndFlashAsync(string port, FirmwareImage fw, Action<string> output)
    {
        var tool = FindEsptool() ?? throw new FileNotFoundException(
            Loc.T("esptool non trovato: usa il pacchetto completo di WinPanel (con la cartella esptool), installa ESP-IDF o metti esptool.exe nel PATH", "esptool not found: use the full WinPanel package (with the esptool folder), install ESP-IDF or put esptool.exe in the PATH"));
        if (fw.FlashArgsDir == null) throw new FileNotFoundException(Loc.T("flash_args non trovato accanto a ", "flash_args not found next to ") + fw.Path);
        output(Loc.T($"Cancellazione della flash su {port}...", $"Erasing the flash on {port}..."));
        if (await Run(tool, $"--chip esp32s3 -p {port} erase-flash", fw.FlashArgsDir, output) != 0) return false;
        output(Loc.T("Scrittura di bootloader, partizioni e firmware...", "Writing bootloader, partitions and firmware..."));
        return await Run(tool, $"--chip esp32s3 -p {port} -b 460800 --before default-reset --after hard-reset write-flash \"@flash_args\"",
            fw.FlashArgsDir, output) == 0;
    }

    /// <summary>Scrive bootloader, partizioni e firmware senza cancellare la flash (come "idf.py flash"): impostazioni,
    /// WiFi, pagine e icone restano. Serve per i pannelli che non si possono aggiornare via OTA (1.1.5).</summary>
    public static async Task<bool> FlashKeepDataAsync(string port, FirmwareImage fw, Action<string> output)
    {
        var tool = FindEsptool() ?? throw new FileNotFoundException("esptool");
        if (fw.FlashArgsDir == null) throw new FileNotFoundException("flash_args");
        output(Loc.T("Scrittura di bootloader, partizioni e firmware...", "Writing bootloader, partitions and firmware..."));
        return await Run(tool, $"--chip esp32s3 -p {port} -b 460800 --before default-reset --after hard-reset write-flash \"@flash_args\"",
            fw.FlashArgsDir, output) == 0;
    }

    public static bool CanFlash(FirmwareImage fw) => fw.FlashArgsDir != null && FindEsptool() != null;

    static async Task<int> Run((string Exe, string Prefix) tool, string args, string dir, Action<string> output)
    {
        var psi = new ProcessStartInfo(tool.Exe, tool.Prefix + args)
        {
            WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        p.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) output(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) output(e.Data); };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await p.WaitForExitAsync();
        return p.ExitCode;
    }
}
