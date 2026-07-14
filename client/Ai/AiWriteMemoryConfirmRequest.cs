namespace GameMemTool.Ai;

public sealed class AiWriteMemoryConfirmRequest
{
    public string Address { get; init; } = "";
    public string ValueType { get; init; } = "Int32";
    public string Value { get; init; } = "";

    public string Summary =>
        $"写入 {Address} ({ValueType}) = {Value}";
}
