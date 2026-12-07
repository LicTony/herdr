using System.Text.Json;
using System.Text.Json.Nodes;

namespace HerdrBtServer;

/// <summary>
/// Receives a JSON request string, dispatches to HerdrBridge, and returns a JSON response string.
/// </summary>
internal static class CommandHandler
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = false,
    };

    public static string Handle(string requestJson)
    {
        try
        {
            var node = JsonNode.Parse(requestJson)
                ?? throw new ArgumentException("Empty JSON.");

            string action = node["action"]?.GetValue<string>()
                ?? throw new ArgumentException("Missing 'action' field.");

            return action switch
            {
                "list_sessions"    => HandleListSessions(),
                "list_workspaces"  => HandleListWorkspaces(),
                "list_panes"       => HandleListPanes(),
                "list_tabs"        => HandleListTabs(node),
                "list_agents"      => HandleListAgents(),
                "focus_workspace"  => HandleFocusWorkspace(node),
                "focus_tab"        => HandleFocusTab(node),
                "focus_agent"      => HandleFocusAgent(node),
                "send_text"        => HandleSendText(node),
                "run_command"      => HandleRunCommand(node),
                "send_prompt"      => HandleSendPrompt(node),
                "attach_session"   => HandleAttachSession(node),
                _                  => Error($"Unknown action: {action}")
            };
        }
        catch (HerdrCommandException ex)
        {
            return Error(ex.Message);
        }
        catch (Exception ex)
        {
            return Error($"Internal error: {ex.Message}");
        }
    }

    // ── Handlers ──────────────────────────────────────────────────────────────

    private static string HandleListSessions()
    {
        var sessions = HerdrBridge.ListSessions();
        return Ok(JsonSerializer.SerializeToNode(sessions, JsonOpts));
    }

    private static string HandleListWorkspaces()
    {
        var workspaces = HerdrBridge.ListWorkspaces();
        return Ok(JsonSerializer.SerializeToNode(workspaces, JsonOpts));
    }

    private static string HandleListPanes()
    {
        var panes = HerdrBridge.ListPanes();
        return Ok(JsonSerializer.SerializeToNode(panes, JsonOpts));
    }

    private static string HandleListTabs(JsonNode node)
    {
        string? workspaceId = node["workspace_id"]?.GetValue<string>();
        var tabs = HerdrBridge.ListTabs(workspaceId);
        return Ok(JsonSerializer.SerializeToNode(tabs, JsonOpts));
    }

    private static string HandleListAgents()
    {
        var agents = HerdrBridge.ListAgents();
        return Ok(JsonSerializer.SerializeToNode(agents, JsonOpts));
    }

    private static string HandleFocusWorkspace(JsonNode node)
    {
        string workspaceId = RequireString(node, "workspace_id");
        HerdrBridge.FocusWorkspace(workspaceId);
        return Ok(null);
    }

    private static string HandleFocusTab(JsonNode node)
    {
        string tabId = RequireString(node, "tab_id");
        HerdrBridge.FocusTab(tabId);
        return Ok(null);
    }

    private static string HandleFocusAgent(JsonNode node)
    {
        string paneId = RequireString(node, "pane_id");
        HerdrBridge.FocusAgent(paneId);
        return Ok(null);
    }

    private static string HandleSendText(JsonNode node)
    {
        string paneId = RequireString(node, "pane_id");
        string text   = RequireString(node, "text");
        HerdrBridge.SendText(paneId, text);
        return Ok(null);
    }

    private static string HandleRunCommand(JsonNode node)
    {
        string paneId   = RequireString(node, "pane_id");
        string command  = RequireString(node, "command");
        HerdrBridge.RunCommand(paneId, command);
        return Ok(null);
    }

    private static string HandleSendPrompt(JsonNode node)
    {
        string paneId  = RequireString(node, "pane_id");
        string prompt  = RequireString(node, "prompt");
        HerdrBridge.SendPrompt(paneId, prompt);
        return Ok(null);
    }

    private static string HandleAttachSession(JsonNode node)
    {
        string sessionName = RequireString(node, "session");
        HerdrBridge.AttachSession(sessionName);
        return Ok(null);
    }

    // ── Response helpers ──────────────────────────────────────────────────────

    private static string Ok(JsonNode? data)
    {
        var response = new JsonObject { ["ok"] = true };
        if (data != null)
            response["data"] = data;
        return response.ToJsonString();
    }

    private static string Error(string message)
    {
        var response = new JsonObject
        {
            ["ok"]    = false,
            ["error"] = message,
        };
        return response.ToJsonString();
    }

    private static string RequireString(JsonNode node, string key)
    {
        return node[key]?.GetValue<string>()
            ?? throw new ArgumentException($"Missing required field: '{key}'");
    }
}
