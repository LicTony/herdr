using System.Diagnostics;
using System.Text.Json;

namespace HerdrBtServer;

/// <summary>
/// Runs herdr CLI commands and returns their output as parsed JSON or plain text.
/// </summary>
internal static class HerdrBridge
{
    /// <summary>
    /// Runs herdr with each value as exactly one argument. ArgumentList quotes every value for the
    /// Windows command line, so request text cannot split into extra arguments or flags.
    /// NUL is rejected because the command line ends at the first NUL, which would cut values short.
    /// </summary>
    private static string Run(params string[] arguments)
    {
        if (arguments.Any(argument => argument.Contains('\0')))
            throw new HerdrCommandException("Invalid request: values must not contain NUL characters.");

        var psi = new ProcessStartInfo
        {
            FileName = "herdr",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
            psi.ArgumentList.Add(argument);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start herdr process.");

        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
            throw new HerdrCommandException($"herdr exited {process.ExitCode}: {stderr.Trim()}");

        return stdout.Trim();
    }

    /// <summary>
    /// herdr reads a dash-leading positional ID as a flag and does not accept "--" to end options,
    /// so IDs and names must be non-empty and must not start with '-'.
    /// </summary>
    private static string Id(string value, string field)
    {
        if (value.Length == 0 || value.StartsWith('-'))
            throw new HerdrCommandException($"Invalid {field}: it must be non-empty and must not start with '-'.");
        return value;
    }

    // ── Sessions ──────────────────────────────────────────────────────────────

    public static List<SessionInfo> ListSessions()
    {
        string output = Run("session", "list");
        return ParseSessionList(output);
    }

    public static void AttachSession(string sessionName)
    {
        try
        {
            Run("session", "attach", Id(sessionName, "session"));
        }
        catch (HerdrCommandException ex) when (ex.Message.Contains("nested herdr"))
        {
            throw new HerdrCommandException(
                "Cannot attach from inside an existing herdr session. " +
                "Run this command from a terminal outside herdr.");
        }
    }

    // ── Workspaces ────────────────────────────────────────────────────────────

    public static List<WorkspaceInfo> ListWorkspaces()
    {
        string output = Run("workspace", "list");
        using var doc = JsonDocument.Parse(output);
        var workspaces = doc.RootElement
            .GetProperty("result")
            .GetProperty("workspaces");

        var result = new List<WorkspaceInfo>();
        foreach (var ws in workspaces.EnumerateArray())
        {
            result.Add(new WorkspaceInfo(
                Id: ws.GetProperty("workspace_id").GetString()!,
                Label: ws.GetProperty("label").GetString()!,
                Number: ws.GetProperty("number").GetInt32(),
                Focused: ws.GetProperty("focused").GetBoolean(),
                PaneCount: ws.GetProperty("pane_count").GetInt32(),
                AgentStatus: ws.GetProperty("agent_status").GetString()!
            ));
        }
        return result;
    }

    public static void FocusWorkspace(string workspaceId)
    {
        Run("workspace", "focus", Id(workspaceId, "workspace_id"));
    }

    // ── Tabs ──────────────────────────────────────────────────────────────────

    public static List<TabInfo> ListTabs(string? workspaceId = null)
    {
        string output = workspaceId != null
            ? Run("tab", "list", "--workspace", Id(workspaceId, "workspace_id"))
            : Run("tab", "list");
        using var doc = JsonDocument.Parse(output);
        var tabs = doc.RootElement
            .GetProperty("result")
            .GetProperty("tabs");

        var result = new List<TabInfo>();
        foreach (var t in tabs.EnumerateArray())
        {
            result.Add(new TabInfo(
                Id: t.GetProperty("tab_id").GetString()!,
                WorkspaceId: t.GetProperty("workspace_id").GetString()!,
                Label: t.GetProperty("label").GetString()!,
                Number: t.GetProperty("number").GetInt32(),
                Focused: t.GetProperty("focused").GetBoolean(),
                PaneCount: t.GetProperty("pane_count").GetInt32(),
                AgentStatus: t.GetProperty("agent_status").GetString()!
            ));
        }
        return result;
    }

    public static void FocusTab(string tabId)
    {
        Run("tab", "focus", Id(tabId, "tab_id"));
    }

    // ── Panes ─────────────────────────────────────────────────────────────────

    public static List<PaneInfo> ListPanes()
    {
        string output = Run("pane", "list");
        using var doc = JsonDocument.Parse(output);
        var panes = doc.RootElement
            .GetProperty("result")
            .GetProperty("panes");

        var result = new List<PaneInfo>();
        foreach (var pane in panes.EnumerateArray())
        {
            string? title = pane.TryGetProperty("terminal_title_stripped", out var t)
                ? t.GetString() : null;
            string? agent = pane.TryGetProperty("agent", out var a)
                ? a.GetString() : null;

            result.Add(new PaneInfo(
                Id: pane.GetProperty("pane_id").GetString()!,
                WorkspaceId: pane.GetProperty("workspace_id").GetString()!,
                TabId: pane.GetProperty("tab_id").GetString()!,
                Title: title ?? "",
                AgentStatus: pane.GetProperty("agent_status").GetString()!,
                Focused: pane.GetProperty("focused").GetBoolean(),
                Cwd: pane.GetProperty("cwd").GetString()!,
                Agent: agent
            ));
        }
        return result;
    }

    public static void SendText(string paneId, string text)
    {
        Run("pane", "send-text", Id(paneId, "pane_id"), text);
    }

    public static void RunCommand(string paneId, string command)
    {
        Run("pane", "run", Id(paneId, "pane_id"), command);
    }

    // ── Agents ────────────────────────────────────────────────────────────────

    public static List<AgentInfo> ListAgents()
    {
        string output = Run("agent", "list");
        using var doc = JsonDocument.Parse(output);
        var agents = doc.RootElement
            .GetProperty("result")
            .GetProperty("agents");

        var result = new List<AgentInfo>();
        foreach (var a in agents.EnumerateArray())
        {
            string? title = a.TryGetProperty("terminal_title_stripped", out var t)
                ? t.GetString() : null;

            result.Add(new AgentInfo(
                PaneId: a.GetProperty("pane_id").GetString()!,
                WorkspaceId: a.GetProperty("workspace_id").GetString()!,
                Agent: a.GetProperty("agent").GetString()!,
                AgentStatus: a.GetProperty("agent_status").GetString()!,
                Cwd: a.GetProperty("cwd").GetString()!,
                Title: title ?? "",
                Focused: a.GetProperty("focused").GetBoolean()
            ));
        }
        return result;
    }

    public static void FocusAgent(string paneId)
    {
        Run("agent", "focus", Id(paneId, "pane_id"));
    }

    public static void SendPrompt(string paneId, string prompt)
    {
        Run("agent", "prompt", Id(paneId, "pane_id"), prompt);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static List<SessionInfo> ParseSessionList(string output)
    {
        var sessions = new List<SessionInfo>();
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines.Skip(1))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            sessions.Add(new SessionInfo(
                Name: parts[0],
                Status: parts[1],
                Directory: parts.Length > 2 ? parts[2] : ""
            ));
        }
        return sessions;
    }
}

// ── Domain records ────────────────────────────────────────────────────────────

internal record SessionInfo(string Name, string Status, string Directory);

internal record WorkspaceInfo(
    string Id,
    string Label,
    int Number,
    bool Focused,
    int PaneCount,
    string AgentStatus);

internal record PaneInfo(
    string Id,
    string WorkspaceId,
    string TabId,
    string Title,
    string AgentStatus,
    bool Focused,
    string Cwd,
    string? Agent);

internal record TabInfo(
    string Id,
    string WorkspaceId,
    string Label,
    int Number,
    bool Focused,
    int PaneCount,
    string AgentStatus);

internal record AgentInfo(
    string PaneId,
    string WorkspaceId,
    string Agent,
    string AgentStatus,
    string Cwd,
    string Title,
    bool Focused);

internal class HerdrCommandException(string message) : Exception(message);
