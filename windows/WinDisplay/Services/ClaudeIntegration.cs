using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WinDisplay.Services;

/// <summary>Collega Claude Code a WinDisplay modificando ~/.claude/settings.json:
///  - hook HTTP (POST a http://127.0.0.1:PORT/claude) per gli eventi di sessione: corpo vuoto in risposta,
///    quindi nessun effetto su Claude; se WinDisplay e' chiuso l'errore non blocca nulla;
///  - status line (solo se non ce n'e' gia' una) che invia i limiti del piano e mostra modello, contesto e limiti.
/// Prima di scrivere salva una copia in settings.json.windisplay-backup. Le voci di WinDisplay si riconoscono
/// dall'indirizzo e si possono rimuovere senza toccare il resto.</summary>
public static class ClaudeIntegration
{
    static readonly string[] Events = { "SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "Notification", "Stop", "SessionEnd" };

    public static string SettingsPath => Path.Combine(ClaudeMonitor.ClaudeDir, "settings.json");

    static string HookUrl(int port) => $"http://127.0.0.1:{port}/claude";

    static string StatusCommand(int port) =>
        $"curl.exe -s -m 2 --data-binary \"@-\" http://127.0.0.1:{port}/claude/statusline";

    static bool IsOurs(JsonNode? h) => (h?["url"]?.ToString() ?? h?["command"]?.ToString() ?? "").Contains("/claude");

    static bool IsOurHook(JsonNode? h) => h?["type"]?.ToString() == "http" && (h["url"]?.ToString() ?? "").Contains("127.0.0.1:") && IsOurs(h);

    static JsonObject Load()
    {
        if (!File.Exists(SettingsPath)) return new JsonObject();
        var text = File.ReadAllText(SettingsPath);
        return string.IsNullOrWhiteSpace(text) ? new JsonObject()
            : JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
              ?? throw new InvalidDataException("settings.json non è un oggetto JSON");
    }

    static void Save(JsonObject o)
    {
        Directory.CreateDirectory(ClaudeMonitor.ClaudeDir);
        if (File.Exists(SettingsPath)) File.Copy(SettingsPath, SettingsPath + ".windisplay-backup", true);
        var tmp = SettingsPath + ".tmp";
        File.WriteAllText(tmp, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, SettingsPath, true);
    }

    public static (bool Hooks, bool StatusLine, bool OtherStatusLine) Status()
    {
        try
        {
            var o = Load();
            bool hooks = o["hooks"] is JsonObject h && Events.All(e =>
                h[e] is JsonArray arr && arr.Any(g => g?["hooks"] is JsonArray hs && hs.Any(IsOurHook)));
            var sl = o["statusLine"]?["command"]?.ToString() ?? "";
            return (hooks, sl.Contains("/claude/statusline"), sl != "" && !sl.Contains("/claude/statusline"));
        }
        catch { return (false, false, false); }
    }

    /// <summary>Aggiunge gli hook e, se possibile, la status line. Restituisce una descrizione di cio' che ha fatto.</summary>
    public static string Install(int port)
    {
        var o = Load();
        RemoveOurs(o);
        var hooks = o["hooks"] as JsonObject ?? new JsonObject();
        o["hooks"] = hooks;
        foreach (var e in Events)
        {
            var arr = hooks[e] as JsonArray ?? new JsonArray();
            hooks[e] = arr;
            arr.Add(new JsonObject
            {
                ["hooks"] = new JsonArray(new JsonObject { ["type"] = "http", ["url"] = HookUrl(port), ["timeout"] = 2 }),
            });
        }
        string sl;
        if (o["statusLine"] == null)
        {
            o["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = StatusCommand(port) };
            sl = "status line aggiunta (limiti del piano, modello e contesto)";
        }
        else sl = "status line già presente e lasciata com'è: i limiti del piano non saranno disponibili";
        Save(o);
        return $"Hook aggiunti per {Events.Length} eventi; {sl}. Copia di sicurezza: settings.json.windisplay-backup. " +
               "Vale per le nuove sessioni di Claude Code (o dopo /hooks).";
    }

    public static string Uninstall()
    {
        var o = Load();
        RemoveOurs(o);
        Save(o);
        return "Integrazione rimossa da settings.json (copia di sicurezza: settings.json.windisplay-backup).";
    }

    static void RemoveOurs(JsonObject o)
    {
        if (o["hooks"] is JsonObject hooks)
        {
            foreach (var e in hooks.Select(kv => kv.Key).ToList())
            {
                if (hooks[e] is not JsonArray arr) continue;
                foreach (var g in arr.ToList())
                {
                    if (g?["hooks"] is not JsonArray hs) continue;
                    foreach (var h in hs.Where(IsOurHook).ToList()) hs.Remove(h);
                    if (hs.Count == 0) arr.Remove(g);
                }
                if (arr.Count == 0) hooks.Remove(e);
            }
            if (hooks.Count == 0) o.Remove("hooks");
        }
        if ((o["statusLine"]?["command"]?.ToString() ?? "").Contains("/claude/statusline")) o.Remove("statusLine");
    }
}
