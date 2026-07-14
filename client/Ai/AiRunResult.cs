namespace GameMemTool.Ai;

public sealed class AiRunResult
{
    public string Text { get; init; } = "";
    public bool HitRoundLimit { get; init; }
    public bool PendingPlan { get; init; }
    public string? PlanText { get; init; }
}
