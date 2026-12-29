using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>Stato di Claude Code per il pannello:
///  - sessioni e stato (al lavoro, aspetta te, ha finito) dagli hook HTTP di Claude Code (POST /claude),
///  - limiti del piano (5 ore, settimana), modello e contesto dalla status line (POST /claude/statusline),
///  - token consumati oggi e nelle ultime 5 ore dai file di sessione in ~/.claude/projects.</summary>
public sealed class ClaudeMonitor
{
    sealed class Session
    {
        public string Id = "", Project = "", State = "idle", Detail = "", Activity = "";
        public DateTime Updated;
    }

    readonly object _lock = new();
    bool _statusSeen;
    readonly Dictionary<string, Session> _sessions = new();
    int _five = -1, _week = -1, _ctx = -1;
    long _fiveReset, _weekReset;
    string _model = "";
    long _tokToday, _tok5h;
    DateTime _scanAt;

    public event Action? Changed;
    /// <summary>Claude aspetta una risposta: progetto, messaggio.</summary>
    public event Action<string, string>? Waiting;

    public static string ClaudeDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

    // ------------------------------------------------------------------ hook

    public void OnHook(string body)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(body) as JsonObject; } catch { return; }
        if (o == null) return;
        string ev = S(o, "hook_event_name"), sid = S(o, "session_id");
        if (sid == "") return;
        string? waitingMsg = null;
        lock (_lock)
        {
            if (ev == "SessionEnd")
            {
                _sessions.Remove(sid);
            }
            else
            {
                if (!_sessions.TryGetValue(sid, out var s))
                {
                    _sessions[sid] = s = new Session { Id = sid };
                    Log.Write(Loc.T($"Claude Code: sessione {sid[..Math.Min(8, sid.Length)]} in {S(o, "cwd")} ({ev})", $"Claude Code: session {sid[..Math.Min(8, sid.Length)]} in {S(o, "cwd")} ({ev})"));
                }
                var cwd = S(o, "cwd");
                // il progetto e' la cartella di avvio della sessione (poi la cartella corrente puo' cambiare)
                if (cwd != "" && (s.Project == "" || ev == "SessionStart")) s.Project = Path.GetFileName(cwd.TrimEnd('\\', '/'));
                s.Updated = DateTime.UtcNow;
                if (o["model"] is JsonNode m) _model = ModelName(m is JsonValue ? m.ToString() : S(m.AsObject(), "id"));
                // gli hook portano anche l'uso della finestra di contesto (stessa forma della status line)
                if (o["context_window"] is JsonObject hcw && hcw["used_percentage"] is JsonValue hup && hup.TryGetValue<double>(out var hp))
                    _ctx = (int)Math.Round(hp);
                switch (ev)
                {
                    case "SessionStart": s.State = "idle"; s.Detail = ""; s.Activity = Loc.T("Sessione avviata", "Session started"); break;
                    case "UserPromptSubmit":
                        s.State = "working";
                        s.Detail = (Loc.It ? "«" : "“") + Trim(S(o, "prompt").Replace('\n', ' '), 106) + (Loc.It ? "»" : "”");
                        s.Activity = Loc.T("Sta pensando...", "Thinking...");
                        break;
                    case "PreToolUse": s.State = "working"; s.Activity = ToolDetail(o); break;
                    case "PostToolUse": s.State = "working"; s.Activity = Loc.T("Sta pensando...", "Thinking..."); break;
                    case "Notification":
                        var type = S(o, "notification_type");
                        if (type is "permission_prompt" or "idle_prompt" or "")
                        {
                            s.State = "waiting";
                            s.Activity = Trim(S(o, "message"), 110);
                            waitingMsg = s.Activity;
                        }
                        break;
                    case "Stop":
                        s.State = "done";
                        var last = S(o, "last_assistant_message");
                        s.Activity = last != "" ? Trim(last.Replace('\n', ' '), 110) : Loc.T("Risposta completata", "Answer completed");
                        break;
                }
            }
        }
        if (waitingMsg != null) Waiting?.Invoke(Current().Project, waitingMsg);
        Changed?.Invoke();
    }

    static string ToolDetail(JsonObject o)
    {
        var tool = S(o, "tool_name");
        var input = o["tool_input"] as JsonObject;
        var (verb, arg) = tool switch
        {
            "Bash" or "PowerShell" => (Loc.T("Esegue", "Running"), S(input, "command")),
            "Read" => (Loc.T("Legge", "Reading"), Path.GetFileName(S(input, "file_path"))),
            "Write" => (Loc.T("Scrive", "Writing"), Path.GetFileName(S(input, "file_path"))),
            "Edit" or "NotebookEdit" => (Loc.T("Modifica", "Editing"), Path.GetFileName(S(input, "file_path"))),
            "Grep" => (Loc.T("Cerca nel codice", "Searching code"), S(input, "pattern")),
            "Glob" => (Loc.T("Cerca file", "Finding files"), S(input, "pattern")),
            "WebFetch" => (Loc.T("Legge la pagina", "Reading page"), S(input, "url")),
            "WebSearch" => (Loc.T("Cerca sul web", "Searching the web"), S(input, "query")),
            "Agent" or "Task" => (Loc.T("Agente", "Agent"), S(input, "description")),
            _ => (tool, ""),
        };
        return Trim(arg == "" ? verb : $"{verb}: {arg.Replace('\n', ' ')}", 110);
    }

    // ------------------------------------------------------------------ status line

    /// <summary>Dati della status line; restituisce la riga da mostrare in Claude Code.</summary>
    public string OnStatusLine(string body)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(body) as JsonObject; } catch { return ""; }
        if (o == null) return "";
        if (!_statusSeen)
        {
            _statusSeen = true;
            Log.Write(o["rate_limits"] != null ? Loc.T("Claude Code: status line collegata, limiti del piano ricevuti", "Claude Code: status line connected, plan limits received")
                                               : Loc.T("Claude Code: status line collegata (limiti non ancora disponibili)", "Claude Code: status line connected (limits not yet available)"));
        }
        lock (_lock)
        {
            if (o["model"] is JsonObject m) _model = ModelName(S(m, "id") != "" ? S(m, "id") : S(m, "display_name"));
            if (o["context_window"] is JsonObject cw && cw["used_percentage"] is JsonNode up) _ctx = (int)Math.Round(up.GetValue<double>());
            if (o["rate_limits"] is JsonObject rl)
            {
                if (rl["five_hour"] is JsonObject f)
                {
                    _five = (int)Math.Round(f["used_percentage"]?.GetValue<double>() ?? -1);
                    _fiveReset = f["resets_at"]?.GetValue<long>() ?? 0;
                }
                if (rl["seven_day"] is JsonObject w)
                {
                    _week = (int)Math.Round(w["used_percentage"]?.GetValue<double>() ?? -1);
                    _weekReset = w["resets_at"]?.GetValue<long>() ?? 0;
                }
            }
        }
        Changed?.Invoke();
        var parts = new List<string> { _model };
        if (_ctx >= 0) parts.Add($"contesto {_ctx}%");
        if (_five >= 0) parts.Add($"5h {_five}%");
        if (_week >= 0) parts.Add($"sett. {_week}%");
        return string.Join(" · ", parts.Where(p => p != ""));
    }

    static string ModelName(string id) => id.StartsWith("claude-") ? id[7..] : id;

    // ------------------------------------------------------------------ consumo dai file di sessione

    /// <summary>Somma i token (input, output e cache) dei messaggi di oggi e delle ultime 5 ore. Al massimo ogni 30 s.</summary>
    public void ScanUsage(bool force = false)
    {
        if (!force && (DateTime.UtcNow - _scanAt).TotalSeconds < 30) return;
        _scanAt = DateTime.UtcNow;
        var dir = Path.Combine(ClaudeDir, "projects");
        if (!Directory.Exists(dir)) return;
        var today = DateTime.Now.Date;
        var since5h = DateTime.UtcNow.AddHours(-5);
        long tToday = 0, t5h = 0;
        var seen = new HashSet<string>();
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*.jsonl", SearchOption.AllDirectories))
            {
                if (File.GetLastWriteTime(f) < today && File.GetLastWriteTimeUtc(f) < since5h) continue;
                using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                string? line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (!line.Contains("\"usage\"")) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var r = doc.RootElement;
                        if (!r.TryGetProperty("message", out var msg) || !msg.TryGetProperty("usage", out var u)) continue;
                        // ogni blocco di una risposta ripete la stessa usage: si conta una volta per messaggio
                        var mid = msg.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "";
                        if (mid != "" && !seen.Add(mid)) continue;
                        if (!r.TryGetProperty("timestamp", out var ts) || !DateTime.TryParse(ts.GetString(), null,
                                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var when)) continue;
                        long n = Num(u, "input_tokens") + Num(u, "output_tokens") + Num(u, "cache_creation_input_tokens") + Num(u, "cache_read_input_tokens");
                        if (when.ToLocalTime().Date == today) tToday += n;
                        if (when >= since5h) t5h += n;
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex) { Log.Write(Loc.T($"Consumo Claude Code: {ex.Message}", $"Claude Code usage: {ex.Message}")); }
        bool ch;
        lock (_lock)
        {
            ch = tToday != _tokToday || t5h != _tok5h;
            _tokToday = tToday;
            _tok5h = t5h;
        }
        if (ch) Changed?.Invoke();
    }

    static long Num(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    // ------------------------------------------------------------------ messaggio per il pannello

    (string Project, string State, string Detail, string Activity, int Count) Current()
    {
        lock (_lock)
        {
            // sessioni senza notizie da 12 ore: chiuse senza SessionEnd
            foreach (var old in _sessions.Values.Where(s => (DateTime.UtcNow - s.Updated).TotalHours > 12).ToList()) _sessions.Remove(old.Id);
            static int Rank(string st) => st switch { "waiting" => 3, "working" => 2, "done" => 1, _ => 0 };
            var top = _sessions.Values.OrderByDescending(s => Rank(s.State)).ThenByDescending(s => s.Updated).FirstOrDefault();
            return top == null ? ("", "idle", "", "", 0) : (top.Project, top.State, top.Detail, top.Activity, _sessions.Count);
        }
    }

    public JsonObject Snapshot()
    {
        var (project, state, detail, activity, count) = Current();
        lock (_lock)
        {
            var o = new JsonObject
            {
                ["t"] = "claude", ["state"] = state, ["project"] = Trim(project, 38), ["detail"] = Trim(detail, 118), ["activity"] = Trim(activity, 118),
                ["sessions"] = count, ["model"] = Trim(_model, 30), ["tokens_today"] = _tokToday, ["tokens_5h"] = _tok5h,
                ["five_h"] = _five, ["week"] = _week, ["ctx"] = _ctx,
            };
            if (_fiveReset > 0) o["five_h_reset"] = _fiveReset;
            if (_weekReset > 0) o["week_reset"] = _weekReset;
            return o;
        }
    }

    static string S(JsonObject? o, string k)
    {
        if (o?[k] is not JsonValue v) return "";
        return v.TryGetValue<string>(out var s) ? s : v.ToString();
    }

    static string Trim(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
