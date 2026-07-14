namespace GameMemTool.Ai;

public enum AiProgressKind
{
    ToolStart,
    ToolEnd,
    RoundInfo,
    ThinkingPlan
}

public sealed class AiProgressEvent
{
    public AiProgressKind Kind { get; init; }
    public string ToolName { get; init; } = "";
    public string? ArgsSummary { get; init; }
    public string? ResultPreview { get; init; }
}
