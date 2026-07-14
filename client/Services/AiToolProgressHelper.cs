using System.Text;
using System.Text.Json;
using GameMemTool.Ai;

namespace GameMemTool.Services;

public static class AiToolProgressHelper
{
    public static string SummarizeArgs(string toolName, string argumentsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            var args = doc.RootElement;
            return toolName switch
            {
                "scan_memory" => Join(
                    Get(args, "mode", "Exact"),
                    Get(args, "value_type", "Int32"),
                    Get(args, "value")),
                "read_memory" or "write_memory" or "query_address_info" or "diagnose_write_failure" =>
                    Join(Get(args, "address"), Get(args, "value_type"), Get(args, "value")),
                "pointer_scan" => Get(args, "address"),
                "aob_scan" => Get(args, "pattern"),
                "save_game_mod" or "save_address_to_mod" or "save_stable_mod" => Join(
                    Get(args, "name"), Get(args, "mod_kind"), Get(args, "resolve_type"), Get(args, "multiplier")),
                "locate_stable_address" => Join(
                    Get(args, "address"), Get(args, "value_type"),
                    Get(args, "pointer_max_level"), Get(args, "pointer_max_offset")),
                "save_gold_mod_pack" => Join(Get(args, "address"), Get(args, "multiplier")),
                "set_hw_breakpoint" => Join(Get(args, "address"), Get(args, "access")),
                "wait_breakpoint" => Get(args, "timeout_ms"),
                "init_heap_trace" => Join(Get(args, "address"), Get(args, "value_type")),
                "start_display_trace" => Get(args, "address"),
                "trace_access_chain_step" or "trace_access_chain_continue" => Get(args, "address"),
                "analyze_breakpoint_hit" => Get(args, "mode"),
                "verify_candidate" => Get(args, "candidate_address"),
                "verify_pointer_chain_restart" => Join(Get(args, "round"), Get(args, "expected_address")),
                "pointer_scan_dual_snapshot" => Join(Get(args, "address"), Get(args, "phase")),
                "export_pointer_chain_archive" => Get(args, "value_type"),
                "locate_code_aob" => Join(Get(args, "rip"), Get(args, "module_hint")),
                "hook_set_intercept" => Join(Get(args, "func_address"), Get(args, "multiplier")),
                "batch_read_memory" => Get(args, "address"),
                "hook_set_multiply" => Join(Get(args, "address"), Get(args, "multiplier")),
                "inject_hook_dll" or "hook_remove" => SummarizeGeneric(args),
                "list_found" => args.TryGetProperty("limit", out var lim) ? $"limit={lim}" : "",
                _ => SummarizeGeneric(args)
            };
        }
        catch
        {
            return "";
        }
    }

    public static string PreviewResult(string result, int maxLines = 2, int maxChars = 120)
    {
        if (string.IsNullOrWhiteSpace(result)) return "（无返回）";
        var lines = result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sb = new StringBuilder();
        for (var i = 0; i < Math.Min(maxLines, lines.Length); i++)
        {
            if (sb.Length > 0) sb.AppendLine();
            sb.Append(lines[i]);
        }
        var text = sb.ToString();
        if (text.Length > maxChars)
            text = text[..maxChars] + "…";
        return text;
    }

    public static string FormatToolBubble(AiProgressEvent ev) => ev.Kind switch
    {
        AiProgressKind.RoundInfo => $"[轮次] {ev.ToolName}",
        AiProgressKind.ThinkingPlan => $"[思路] {ev.ToolName}",
        AiProgressKind.ToolStart => string.IsNullOrWhiteSpace(ev.ArgsSummary)
            ? $"[工具] {ev.ToolName} …"
            : $"[工具] {ev.ToolName} · {ev.ArgsSummary}",
        AiProgressKind.ToolEnd => string.IsNullOrWhiteSpace(ev.ResultPreview)
            ? $"[工具] ✓ {ev.ToolName}"
            : $"[工具] ✓ {ev.ToolName} → {ev.ResultPreview}",
        _ => ev.ToolName
    };

    private static string SummarizeGeneric(JsonElement args)
    {
        var parts = new List<string>();
        foreach (var prop in args.EnumerateObject().Take(3))
        {
            var v = prop.Value.ValueKind == JsonValueKind.String
                ? prop.Value.GetString()
                : prop.Value.ToString();
            if (!string.IsNullOrWhiteSpace(v))
                parts.Add($"{prop.Name}={v}");
        }
        return string.Join(", ", parts);
    }

    private static string Get(JsonElement args, string key, string def = "") =>
        args.TryGetProperty(key, out var p)
            ? p.ValueKind == JsonValueKind.String ? p.GetString() ?? def : p.ToString()
            : def;

    private static string Join(params string?[] parts) =>
        string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
}
