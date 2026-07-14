using GameMemTool.Ai;

namespace GameMemTool.Services;

public static class AiPlanPhaseService
{
    public const string PlanSystemPrompt =
        "你是游戏内存修改规划助手。根据用户目标输出 JSON 计划，**不要**执行任何工具。\n" +
        "结构：{\"goal\":\"...\",\"steps\":[\"...\"],\"toolsExpected\":[\"save_gold_mod_pack\"],\"useWriteBreakpoint\":true,\"notes\":\"...\"}\n" +
        "步骤应简洁：确认地址类型 → 可选写断点溯源 → save_gold_mod_pack 或 save_game_mod → 验证。";

    public static async Task<string> GeneratePlanAsync(
        DeepSeekClient client,
        string userMessage,
        string? contextPrefix,
        CancellationToken ct)
    {
        var prompt = string.IsNullOrWhiteSpace(contextPrefix)
            ? userMessage
            : contextPrefix.TrimEnd() + "\n\n" + userMessage;
        return await client.ChatAsync(PlanSystemPrompt, prompt, ct).ConfigureAwait(false);
    }
}
