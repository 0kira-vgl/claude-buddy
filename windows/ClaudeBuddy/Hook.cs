using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace ClaudeBuddy;

/// What Claude Code runs: `ClaudeBuddy.exe --hook <state>` on its hooks and `ClaudeBuddy.exe --statusline`
/// as its status line. Same files and format as the Mac hook (hooks/claudebar-hook.sh), so the app reads
/// them the same way. Never prints anything (UserPromptSubmit output would be added to the prompt) and never
/// fails: a broken hook must not get in Claude's way.
public static class Hook
{
    public static int Run(string state)
    {
        try { Record(state, ReadStdin()); } catch { }
        return 0;
    }

    public static int StatusLine()
    {
        try
        {
            var input = ReadStdin();
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(input) ? "{}" : input);
            var sid = Clean(Str(doc.RootElement, "session_id"), Sid);
            if (sid == "") sid = "default";
            Directory.CreateDirectory(Paths.Status);
            WriteAtomic(Path.Combine(Paths.Status, sid + ".json"), input);
            // Tag the snapshot with the logged-in account, so another account's usage is never shown.
            WriteAtomic(Path.Combine(Paths.Status, sid + ".account"), AccountId());
        }
        catch { }
        return 0;
    }

    const string Sid = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";
    const string ToolChars = Sid + ".";

    static void Record(string state, string input)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(input) ? "{}" : input);
        var root = doc.RootElement;
        var sid = Clean(Str(root, "session_id"), Sid);
        if (sid == "") sid = "default";
        var tool = Clean(Str(root, "tool_name"), ToolChars);
        var f = Path.Combine(Paths.Sessions, sid);
        Directory.CreateDirectory(Paths.Sessions);

        // Milestones for the "done" celebration: a successful git push / commit / test run.
        if (tool == "Bash" && Str(root, "hook_event_name") == "PostToolUse"
            && root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object)
        {
            var cmd = Str(ti, "command");
            string kind = cmd.Contains("git push") ? "push"
                : cmd.Contains("git commit") ? "commit"
                : new[] { "npm test", "npm run test", "pnpm test", "yarn test", "bun test", "pytest", "go test", "cargo test",
                          "dotnet test", "vitest", "jest", "rspec", "phpunit", "mix test" }.Any(cmd.Contains) ? "tests" : "";
            if (kind != "")
            {
                Directory.CreateDirectory(Paths.Events);
                File.AppendAllText(Path.Combine(Paths.Events, sid), $"{kind} {Now()}\n");
            }
        }

        var transcript = Str(root, "transcript_path");
        var cwd = Str(root, "cwd");
        if (transcript != "" && state != "end") WriteMeta(sid, transcript, cwd);

        if (state == "end")
        {
            foreach (var p in new[] { f, Path.Combine(Paths.Meta, sid), Path.Combine(Paths.Events, sid) })
                try { File.Delete(p); } catch { }
            return;
        }

        long now = Now();
        string pstate = "";
        long psince = now, pwork = now;
        if (File.Exists(f))
        {
            var parts = File.ReadAllText(f).Trim().Split(' ');
            if (parts.Length >= 3)
            {
                pstate = parts[0];
                long.TryParse(parts[1], out psince);
                long.TryParse(parts[2], out pwork);
            }
        }
        long since = now, work = now;
        bool busy = pstate is "working" or "waiting";
        switch (state)
        {
            case "working":
                if (busy) work = pwork;
                if (pstate == "working") since = psince;
                break;
            case "waiting":
            case "done":
                if (busy) work = pwork;
                if (pstate == state) since = psince;
                break;
        }
        WriteAtomic(f, $"{state} {since} {work} {now} {tool}\n");
    }

    /// Lines as on the Mac: transcript, cwd, app, ancestor pids (unused here), project, branch,
    /// project commands, how Claude Code was started; plus line 9: the terminal hosting it.
    static void WriteMeta(string sid, string transcript, string cwd)
    {
        string project = cwd == "" ? "" : Path.GetFileName(cwd.TrimEnd('\\', '/'));
        string branch = "";
        // Read the branch straight from .git (no git process): walk up to the repository root.
        for (var dir = cwd == "" ? null : new DirectoryInfo(cwd); dir != null; dir = dir.Parent)
        {
            var git = Path.Combine(dir.FullName, ".git");
            string? head = null;
            if (Directory.Exists(git)) head = Path.Combine(git, "HEAD");
            else if (File.Exists(git))   // a worktree: ".git" names the real git dir
            {
                var line = File.ReadAllText(git).Trim();
                if (line.StartsWith("gitdir:")) head = Path.Combine(line[7..].Trim(), "HEAD");
            }
            if (head == null) continue;
            project = dir.Name;
            if (File.Exists(head))
            {
                var h = File.ReadAllText(head).Trim();
                if (h.StartsWith("ref: refs/heads/")) branch = h["ref: refs/heads/".Length..];
            }
            break;
        }
        var cmds = new StringBuilder();
        if (cwd != "")
        {
            try
            {
                var c = Path.Combine(cwd, ".claude", "commands");
                if (Directory.Exists(c)) foreach (var md in Directory.GetFiles(c, "*.md")) cmds.Append(' ').Append(Path.GetFileNameWithoutExtension(md));
                var s = Path.Combine(cwd, ".claude", "skills");
                if (Directory.Exists(s))
                    foreach (var d in Directory.GetDirectories(s))
                        if (File.Exists(Path.Combine(d, "SKILL.md"))) cmds.Append(' ').Append(Path.GetFileName(d));
            }
            catch { }
        }
        var entry = Clean(Environment.GetEnvironmentVariable("CLAUDE_CODE_ENTRYPOINT") ?? "", ToolChars);
        var host = Environment.GetEnvironmentVariable("TERM_PROGRAM") == "vscode" ? "vscode"
            : !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WT_SESSION")) ? "wt" : "";
        Directory.CreateDirectory(Paths.Meta);
        WriteAtomic(Path.Combine(Paths.Meta, sid),
            string.Join("\n", transcript, cwd, "", "", project, branch, cmds.ToString().Trim(), entry, host) + "\n");
    }

    static string AccountId()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Paths.ClaudeJson));
            if (doc.RootElement.TryGetProperty("oauthAccount", out var a) && a.ValueKind == JsonValueKind.Object)
                return Clean(Str(a, "accountUuid"), Sid);
        }
        catch { }
        return "";
    }

    static string ReadStdin()
    {
        try
        {
            using var stdin = Console.OpenStandardInput();
            using var reader = new StreamReader(stdin, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch { return ""; }
    }

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static string Clean(string s, string allowed) => new(s.Where(allowed.Contains).ToArray());

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
