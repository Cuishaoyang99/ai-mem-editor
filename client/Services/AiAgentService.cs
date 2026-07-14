using GameMemTool.Ai;
using GameMemTool.Native;
using GameMemTool.Services;

namespace GameMemTool.Services;

public class AiAgentService
{
    private const int ToolResultMaxChars = 2048;
    private const int HistoryCompressAfterRounds = 4;
    private const int MaxAutoContinues = 4;

    private readonly DeepSeekClient _client = new();
    private readonly MainWindow _main;
    private readonly AiMemoryTools _tools;

    public AiAgentService(MainWindow main)
    {
        _main = main;
        _tools = new AiMemoryTools(main);
    }

    public Func<AiWriteMemoryConfirmRequest, CancellationToken, Task<bool>>? WriteMemoryConfirmAsync { get; set; }

    public Task<AiRunResult> RunAsync(
        IList<ChatMessageDto> history,
        string userMessage,
        CancellationToken ct = default,
        bool prependContext = true,
        IProgress<AiProgressEvent>? progress = null,
        bool skipPlanPhase = false) =>
        RunInternalAsync(history, userMessage, ct, prependContext, progress, isContinue: false, skipPlanPhase: skipPlanPhase);

    public Task<AiRunResult> ContinueAsync(
        IList<ChatMessageDto> history,
        CancellationToken ct = default,
        IProgress<AiProgressEvent>? progress = null) =>
        RunInternalAsync(history, "请继续完成未完成的任务，优先 save_game_mod / save_gold_mod_pack（enabled=false）。", ct,
            prependContext: false, progress, isContinue: true, skipPlanPhase: true);

    public Task<AiRunResult> ExecutePlanAsync(
        IList<ChatMessageDto> history,
        string planText,
        CancellationToken ct = default,
        IProgress<AiProgressEvent>? progress = null)
    {
        var msg = "请按以下计划执行（使用工具完成）：\n" + planText;
        return RunInternalAsync(history, msg, ct, prependContext: false, progress, isContinue: false, skipPlanPhase: true);
    }

    private async Task<AiRunResult> RunInternalAsync(
        IList<ChatMessageDto> history,
        string userMessage,
        CancellationToken ct,
        bool prependContext,
        IProgress<AiProgressEvent>? progress,
        bool isContinue,
        bool skipPlanPhase)
    {
        if (isContinue)
        {
            StripRoundLimitFallback(history);
            var sessionPrefix = BuildSessionContextPrefix();
            var continueMsg = string.IsNullOrWhiteSpace(sessionPrefix)
                ? userMessage
                : sessionPrefix + "\n\n" + userMessage;
            history.Add(new ChatMessageDto { Role = "user", Content = continueMsg });
        }
        else
        {
            var experiencePending = _main.ConsumeAiExperiencePending();
            var injectFullContext = prependContext && history.Count == 0;
            var injectExperienceContext = prependContext && experiencePending;
            if (injectFullContext || injectExperienceContext)
            {
                var sb = new System.Text.StringBuilder();
                if (injectFullContext)
                {
                    var attach = BuildSessionContextPrefix();
                    if (!string.IsNullOrWhiteSpace(attach))
                        sb.AppendLine(attach);
                    var found = _main.BuildFoundContextSummary(5);
                    if (!string.IsNullOrWhiteSpace(found))
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(found);
                    }
                }
                var mods = _tools.BuildModifierContextPrefix();
                if (!string.IsNullOrWhiteSpace(mods))
                {
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(mods);
                }
                var contextPrefix = sb.Length > 0 ? sb.ToString().TrimEnd() : null;
                if (contextPrefix != null)
                    userMessage = contextPrefix + "\n\n" + userMessage;
            }
            history.Add(new ChatMessageDto { Role = "user", Content = userMessage });
        }

        var cfg = AiConfigStorage.Load();

        if (!isContinue && !skipPlanPhase && cfg.UseTwoPhasePlan && history.Count(m => m.Role == "user") <= 1)
        {
            var plan = await AiPlanPhaseService.GeneratePlanAsync(_client, userMessage, null, ct).ConfigureAwait(false);
            history.Add(new ChatMessageDto { Role = "assistant", Content = plan });
            return new AiRunResult { Text = plan, PendingPlan = true, PlanText = plan };
        }

        if (!isContinue && AiTaskClassifier.IsKnowledgeOnly(userMessage))
        {
            var reply = await _client.ChatAsync(AiPrompts.AssistantSystem, userMessage, ct).ConfigureAwait(false);
            history.Add(new ChatMessageDto { Role = "assistant", Content = reply });
            return new AiRunResult { Text = reply };
        }

        var maxRounds = Math.Clamp(cfg.MaxToolRounds, 4, 32);
        var autoContinues = 0;

        while (true)
        {
            for (var round = 0; round < maxRounds; round++)
            {
                progress?.Report(new AiProgressEvent
                {
                    Kind = AiProgressKind.RoundInfo,
                    ToolName = $"第 {round + 1}/{maxRounds} 轮"
                });

                CompressToolHistory(history, round);

                var result = await _client.ChatWithToolsAsync(
                    AiPrompts.AssistantSystem, history, AiMemoryTools.GetToolDefinitions(), ct).ConfigureAwait(false);

                if (result.ToolCalls is not { Count: > 0 })
                {
                    var text = result.Content ?? "（无回复）";
                    history.Add(new ChatMessageDto { Role = "assistant", Content = text });
                    return new AiRunResult { Text = text };
                }

                history.Add(new ChatMessageDto
                {
                    Role = "assistant",
                    Content = result.Content,
                    ToolCalls = result.ToolCalls
                });

                if (!string.IsNullOrWhiteSpace(result.Content))
                {
                    progress?.Report(new AiProgressEvent
                    {
                        Kind = AiProgressKind.ThinkingPlan,
                        ToolName = result.Content.Trim()
                    });
                }

                foreach (var call in result.ToolCalls)
                {
                    var toolName = call.Function.Name;
                    var argsJson = call.Function.Arguments;
                    _tools.LastUserMessage = userMessage;

                    progress?.Report(new AiProgressEvent
                    {
                        Kind = AiProgressKind.ToolStart,
                        ToolName = toolName,
                        ArgsSummary = AiToolProgressHelper.SummarizeArgs(toolName, argsJson)
                    });

                    string toolResult;
                    if (AiToolPolicy.RequiresWriteConfirm(toolName))
                    {
                        if (!await TryConfirmWriteMemoryAsync(argsJson, ct).ConfigureAwait(false))
                            toolResult = "【G4 用户取消】未确认 write_memory，已跳过写入。";
                        else
                            toolResult = await _tools.ExecuteAsync(toolName, argsJson, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        toolResult = await _tools.ExecuteAsync(toolName, argsJson, ct).ConfigureAwait(false);
                    }

                    toolResult = TruncateToolResult(toolResult);

                    progress?.Report(new AiProgressEvent
                    {
                        Kind = AiProgressKind.ToolEnd,
                        ToolName = toolName,
                        ResultPreview = AiToolProgressHelper.PreviewResult(toolResult)
                    });

                    history.Add(new ChatMessageDto
                    {
                        Role = "tool",
                        ToolCallId = call.Id,
                        Content = toolResult
                    });
                }
            }

            if (autoContinues >= MaxAutoContinues)
                break;

            autoContinues++;
            StripRoundLimitFallback(history);
            history.Add(new ChatMessageDto
            {
                Role = "user",
                Content = "【自动续跑】请继续完成 save_game_mod 等剩余步骤（enabled=false）。"
            });
        }

        const string fallback = "已达到工具调用轮次上限。可点击「继续执行」让 AI 接着完成 save_game_mod 等操作。";
        history.Add(new ChatMessageDto { Role = "assistant", Content = fallback });
        return new AiRunResult { Text = fallback, HitRoundLimit = true };
    }

    private async Task<bool> TryConfirmWriteMemoryAsync(string argsJson, CancellationToken ct)
    {
        if (WriteMemoryConfirmAsync == null)
            return true;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(
                string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson);
            var args = doc.RootElement;
            var address = args.TryGetProperty("address", out var a) ? a.GetString() ?? "" : "";
            var valueType = args.TryGetProperty("value_type", out var vt) ? vt.GetString() ?? "Int32" : "Int32";
            var value = args.TryGetProperty("value", out var v) ? v.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(address))
                return true;

            var request = new AiWriteMemoryConfirmRequest
            {
                Address = address,
                ValueType = valueType,
                Value = value
            };
            return await WriteMemoryConfirmAsync(request, ct).ConfigureAwait(false);
        }
        catch
        {
            return true;
        }
    }

    internal static void CompressToolHistory(IList<ChatMessageDto> history, int currentRound)
    {
        if (currentRound < HistoryCompressAfterRounds) return;
        var toolIndices = new List<int>();
        for (var i = 0; i < history.Count; i++)
        {
            if (history[i].Role == "tool")
                toolIndices.Add(i);
        }
        if (toolIndices.Count <= 6) return;
        var compressCount = toolIndices.Count - 4;
        for (var c = 0; c < compressCount; c++)
        {
            var idx = toolIndices[c];
            var content = history[idx].Content ?? "";
            if (content.Length <= 200) continue;
            var firstLine = content.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? content;
            if (firstLine.Length > 180) firstLine = firstLine[..180] + "…";
            history[idx].Content = firstLine + "\n（较早工具结果已压缩）";
        }
    }

    internal static string TruncateToolResult(string toolResult)
    {
        if (string.IsNullOrEmpty(toolResult) || toolResult.Length <= ToolResultMaxChars)
            return toolResult;
        return toolResult[..ToolResultMaxChars] + "\n…（结果过长已截断，请缩小 limit 或使用 batch_read_memory）";
    }

    private static void StripRoundLimitFallback(IList<ChatMessageDto> history)
    {
        if (history.Count == 0) return;
        var last = history[^1];
        if (last.Role == "assistant" && last.Content?.Contains("工具调用轮次上限") == true)
            history.RemoveAt(history.Count - 1);
    }

    private string BuildSessionContextPrefix()
    {
        var sb = new System.Text.StringBuilder();
        var proc = _main.GetAttachedProcess();
        if (proc == null)
            sb.AppendLine("## 进程\n未附加进程");
        else
            sb.AppendLine($"## 进程\n进程: {proc.Name}, PID: {proc.Pid}, 架构: {proc.ArchLabel}位");

        if (DetectUnityIl2Cpp())
        {
            sb.AppendLine();
            sb.AppendLine("## Unity IL2CPP");
            sb.AppendLine("检测到 GameAssembly.dll/UnityPlayer.dll：收入/经验倍率须 save hook_func+AOB，禁止对余额 hook_multiply 与 AI 即时 inject_hook。");
        }

        return sb.ToString().TrimEnd();
    }

    private bool DetectUnityIl2Cpp()
    {
        foreach (var item in _main.GetFoundResults())
        {
            if (item.ModuleName.Contains("GameAssembly", StringComparison.OrdinalIgnoreCase) ||
                item.ModuleName.Contains("UnityPlayer", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        foreach (var item in _main.GetAddressListItems())
        {
            var mod = new System.Text.StringBuilder(260);
            if (GmeNative.GME_QueryModuleInfo(item.Address, mod, (uint)mod.Capacity, out _) &&
                (mod.ToString().Contains("GameAssembly", StringComparison.OrdinalIgnoreCase) ||
                 mod.ToString().Contains("UnityPlayer", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    public void Dispose() => _client.Dispose();
}
