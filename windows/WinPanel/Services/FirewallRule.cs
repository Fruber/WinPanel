using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>Regola del firewall di Windows per il pannello web: TCP in ingresso sulla porta, solo reti private.
/// Aggiungerla richiede i permessi di amministratore (conferma UAC).</summary>
public static class FirewallRule
{
    public const string Name = "WinPanel - pannello web";

    static async Task<(int Code, string Out)> Netsh(string args, bool elevated)
    {
        var psi = new ProcessStartInfo("netsh.exe", args) { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        if (elevated)
        {
            psi.UseShellExecute = true;
            psi.Verb = "runas";
        }
        else
        {
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
        }
        using var p = Process.Start(psi)!;
        var output = elevated ? "" : await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, output);
    }

    /// <summary>La regola esiste ed e' per questa porta?</summary>
    public static async Task<bool> ExistsAsync(int port)
    {
        try
        {
            var (code, output) = await Netsh($"advfirewall firewall show rule name=\"{Name}\"", false);
            return code == 0 && output.Contains(port.ToString());
        }
        catch { return false; }
    }

    /// <summary>Crea (o ricrea per una nuova porta) la regola. Restituisce un messaggio per l'utente.</summary>
    public static async Task<string> AddAsync(int port)
    {
        try
        {
            var args = $"advfirewall firewall delete rule name=\"{Name}\" & netsh advfirewall firewall add rule name=\"{Name}\" " +
                       $"dir=in action=allow protocol=TCP localport={port} profile=private";
            // un solo prompt UAC per eliminare la vecchia regola e aggiungere la nuova
            var psi = new ProcessStartInfo("cmd.exe", "/c netsh " + args)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true,
            };
            using var p = Process.Start(psi)!;
            await p.WaitForExitAsync();
            if (await ExistsAsync(port))
            {
                Log.Write(Loc.T($"Firewall: porta {port} aperta per le reti private", $"Firewall: port {port} opened for private networks"));
                return Loc.T($"Porta {port} aperta nel firewall di Windows (solo reti private).", $"Port {port} opened in Windows Firewall (private networks only).");
            }
            return Loc.T("La regola del firewall non risulta creata.", "The firewall rule was not created.");
        }
        catch (Win32Exception)
        {
            return Loc.T("Richiesta di amministratore annullata: la porta non è stata aperta nel firewall.", "Administrator request cancelled: the port was not opened in the firewall.");
        }
        catch (Exception ex) { return "Firewall: " + ex.Message; }
    }

    public static async Task RemoveAsync()
    {
        try { await Netsh($"advfirewall firewall delete rule name=\"{Name}\"", true); } catch { }
    }
}
