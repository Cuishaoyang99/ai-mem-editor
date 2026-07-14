namespace GameMemTool.Services;

public static class AiTaskClassifier
{
    private static readonly string[] KnowledgeKeywords =
    [
        "什么是", "什么叫", "解释", "区别", "原理", "怎么理解", "how does", "what is"
    ];

    private static readonly string[] ActionKeywords =
    [
        "扫描", "找", "改", "保存", "hook", "断点", "写入", "读取", "金币", "修改器",
        "scan", "save", "read", "write", "found", "aob", "pointer", "倍率", "地址"
    ];

    public static bool IsKnowledgeOnly(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        var lower = message.ToLowerInvariant();
        var hasKnowledge = KnowledgeKeywords.Any(k => lower.Contains(k, StringComparison.OrdinalIgnoreCase));
        if (!hasKnowledge) return false;
        return !ActionKeywords.Any(k => lower.Contains(k, StringComparison.OrdinalIgnoreCase));
    }
}
