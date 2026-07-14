using System.Text.Json.Serialization;

namespace GameMemTool.Ai;

public class ChatMessageDto
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = "";

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("tool_calls")]
    public List<ToolCallDto>? ToolCalls { get; set; }

    [JsonPropertyName("tool_call_id")]
    public string? ToolCallId { get; set; }
}

public class ToolCallDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "function";

    [JsonPropertyName("function")]
    public ToolFunctionCallDto Function { get; set; } = new();
}

public class ToolFunctionCallDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = "";
}

public class ChatCompletionResult
{
    public string? Content { get; set; }
    public List<ToolCallDto>? ToolCalls { get; set; }
    public string FinishReason { get; set; } = "";
}

public class UiChatMessage
{
    public bool IsUser { get; set; }
    public string Text { get; set; } = "";
    public bool IsThinking { get; set; }
}
