using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ClaudeBuddy;

public enum Mood { Idle, Working, Waiting, Done }

public sealed record Session(string Id, string State, double Since, double WorkStart, double Updated, string Tool);

/// What to show: the sprite scene, its time, and the words.
public sealed record SceneInfo(Mood Mood, string Key, double T, string Title, string Subtitle, string Short);

/// Reads the session files the hook writes and works out the mood. A port of the Mac app's StatusModel.
public sealed class StatusModel
{
    public const double DoneHold = 60, StaleWorking = 20 * 60;
    static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static double Now() => Clock.Elapsed.TotalSeconds;
    static double Epoch() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    public Mood Mood { get; private set; } = Mood.Idle;
    public double AnimStart { get; private set; } = Now();
    public IReadOnlyList<Session> Sessions => sessions;
    public bool Previewing => preview != null;
    public event Action<Mood>? MoodChanged;

    List<Session> sessions = new();
    (Mood mood, double until, string activity, string celebration)? preview;

    public void Tick()
    {
        sessions = ReadSessions();
        var m = Compute();
        if (preview is { } p)
        {
            if (Now() < p.until) m = p.mood; else preview = null;
        }
        if (m != Mood)
        {
            Mood = m;
            AnimStart = Now();
            MoodChanged?.Invoke(m);
        }
    }

    /// Shows a mood for a while, as if Claude were in it (menu → Preview, and the screenshot tests).
    public void StartPreview(Mood m, string activity = "command", string celebration = "normal", double seconds = 12)
    {
        preview = (m, Now() + seconds, activity, celebration);
        Mood = m == Mood.Idle ? Mood.Working : Mood.Idle;   // force a change so the animation restarts
        Tick();
    }

    static List<Session> ReadSessions()
    {
        var list = new List<Session>();
        if (!Directory.Exists(Paths.Sessions)) return list;
        double now = Epoch();
        foreach (var path in Directory.GetFiles(Paths.Sessions))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith(".") || name.EndsWith(".tmp")) continue;
            string text;
            try { text = File.ReadAllText(path); } catch { continue; }
            var parts = text.Trim().Split(' ', 5);
            if (parts.Length < 4 || !double.TryParse(parts[1], out var since) || !double.TryParse(parts[2], out var ws)
                || !double.TryParse(parts[3], out var up)) continue;
            if (now - up > 12 * 3600) { try { File.Delete(path); } catch { } continue; }   // abandoned session
            list.Add(new Session(name, parts[0], since, ws, up, parts.Length > 4 ? parts[4] : ""));
        }
        return list;
    }

    public IEnumerable<Session> Working => sessions.Where(s => s.State == "working" && Epoch() - s.Updated < StaleWorking);
    public IEnumerable<Session> Waiting => sessions.Where(s => s.State == "waiting");
    public IEnumerable<Session> Done => sessions.Where(s => s.State == "done" && Epoch() - s.Since < DoneHold);

    Mood Compute() =>
        Waiting.Any() ? Mood.Waiting : Working.Any() ? Mood.Working : Done.Any() ? Mood.Done : Mood.Idle;

    /// The session the bar is about: the one driving the mood, else the most recent.
    public Session? FocusSession
    {
        get
        {
            var group = (Mood switch { Mood.Waiting => Waiting, Mood.Working => Working, Mood.Done => Done, _ => sessions }).ToList();
            if (group.Count == 0) group = sessions;
            return group.OrderByDescending(s => s.Updated).FirstOrDefault();
        }
    }

    public static string[] Meta(string sid)
    {
        try { return File.ReadAllText(Path.Combine(Paths.Meta, sid)).Split('\n'); } catch { return Array.Empty<string>(); }
    }

    public SceneInfo Scene()
    {
        double t = Now() - AnimStart;
        double now = Epoch();
        switch (Mood)
        {
            case Mood.Waiting:
            {
                int n = Waiting.Count();
                return new SceneInfo(Mood, "waiting", t, "Needs you",
                    n > 1 ? $"{n} sessions are asking for permission" : "Claude is asking for permission", "!");
            }
            case Mood.Working:
            {
                var dots = new string('.', (int)(t * 2.5) % 4);
                var w = Working.OrderByDescending(s => s.Updated).ToList();
                string activity, sub;
                double secs;
                if (preview is { } p)
                {
                    activity = p.activity;
                    secs = t;
                    sub = $"{Label(SampleTool(activity))} · {Duration(t)}";
                }
                else if (w.Count > 0)
                {
                    activity = Activity(w[0].Tool);
                    secs = now - w[0].WorkStart;
                    sub = $"{Label(w[0].Tool)} · {Duration(secs)}";
                    if (w.Count > 1) sub += $" · {w.Count} sessions";
                }
                else { activity = "build"; secs = t; sub = "Working"; }
                int seed = (int)((long)(w.FirstOrDefault()?.WorkStart ?? 0) % SpinnerVerbs.Length);
                var verb = SpinnerVerbs[(seed + (int)(t / 3.2) * 11) % SpinnerVerbs.Length];
                return new SceneInfo(Mood, "work-" + activity, t, verb + dots, sub, Short(secs));
            }
            case Mood.Done:
            {
                var sub = "All finished";
                var cel = preview?.celebration ?? "normal";
                var s = Done.OrderByDescending(x => x.Since).FirstOrDefault();
                if (preview == null && s != null && s.WorkStart > 0 && s.Since > s.WorkStart)
                {
                    sub = $"Finished in {Duration(s.Since - s.WorkStart)}";
                    cel = Celebration(s.Id, s.WorkStart);
                }
                sub = cel switch { "push" => "Pushed · ", "commit" => "Committed · ", "tests" => "Tests passed · ", _ => "" } + sub;
                return new SceneInfo(Mood, "done-" + cel, t, "Done!", sub, "✓");
            }
            default:
            {
                bool night = IsNight();
                return new SceneInfo(Mood, night ? "sleep" : "idle", t, night ? "Sleeping" : "Ready",
                    night ? "Waiting for your prompt · zzz" : "Waiting for your prompt", "");
            }
        }
    }

    static string Short(double secs)
    {
        int s = (int)Math.Max(0, secs);
        return s < 60 ? $"{s}s" : s < 3600 ? $"{s / 60}m" : $"{s / 3600}h";
    }

    /// 11 pm to 6 am, like the Mac.
    static bool IsNight()
    {
        if (!Settings.Get("NightMode", true)) return false;
        int h = DateTime.Now.Hour;
        return h >= 23 || h < 6;
    }

    /// What a finished turn achieved, from the events the hook logged.
    static string Celebration(string sid, double since)
    {
        var rank = new Dictionary<string, int> { ["normal"] = 0, ["tests"] = 1, ["commit"] = 2, ["push"] = 3 };
        string best = "normal";
        try
        {
            foreach (var line in File.ReadAllLines(Path.Combine(Paths.Events, sid)))
            {
                var parts = line.Split(' ');
                if (parts.Length < 2 || !double.TryParse(parts[1], out var ts) || ts < since - 1) continue;
                if (rank.TryGetValue(parts[0], out var r) && r > rank[best]) best = parts[0];
            }
        }
        catch { }
        return best;
    }

    public static string Activity(string tool)
    {
        switch (tool)
        {
            case "Bash": case "BashOutput": case "KillShell": case "Monitor": case "PowerShell": return "command";
            case "Edit": case "MultiEdit": case "Write": case "NotebookEdit": case "TodoWrite": return "write";
            case "Read": return "read";
            case "Grep": case "Glob": case "LS": case "ToolSearch": return "search";
            case "WebFetch": case "WebSearch": return "web";
            case "Task": case "Agent": return "agent";
            case "": return "think";
        }
        var t = tool.ToLowerInvariant();
        if (t.Contains("browser") || t.Contains("chrome") || t.Contains("fetch")) return "web";
        if (t.Contains("search") || t.Contains("find")) return "search";
        return "build";
    }

    static string SampleTool(string activity) => activity switch
    {
        "read" => "Read", "write" => "Edit", "command" => "Bash", "web" => "WebFetch",
        "search" => "Grep", "agent" => "Agent", "think" => "", _ => "mcp__x",
    };

    public static string Label(string tool) => tool switch
    {
        "" => "Thinking",
        "Bash" or "BashOutput" or "KillShell" or "PowerShell" => "Running a command",
        "Edit" or "MultiEdit" or "Write" or "NotebookEdit" => "Editing files",
        "Read" => "Reading files",
        "Grep" or "Glob" or "LS" => "Searching the code",
        "WebFetch" or "WebSearch" => "Browsing the web",
        "Task" or "Agent" => "Running a subagent",
        "TodoWrite" => "Planning",
        _ => tool.StartsWith("mcp__") ? "Using a tool" : tool,
    };

    public static string Duration(double secs)
    {
        int s = (int)Math.Max(0, secs);
        if (s < 60) return $"{s}s";
        if (s < 3600) return $"{s / 60}m {s % 60}s";
        return $"{s / 3600}h {s % 3600 / 60}m";
    }

    /// The playful words Claude Code shows while it works (same list as the Mac).
    static readonly string[] SpinnerVerbs =
    {
        "Forging", "Herding", "Stewing", "Brewing", "Ideating", "Crafting", "Honking",
        "Hustling", "Whirring", "Thinking", "Clauding", "Doodling", "Noodling", "Hatching",
        "Finagling", "Churning", "Shucking", "Puttering", "Tinkering", "Moseying", "Conjuring",
        "Mustering", "Wrangling", "Pondering", "Crunching", "Cogitating", "Marinating", "Simmering",
    };
}
