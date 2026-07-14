using System.Text.Json.Serialization;

namespace GameMemTool.Ai;

public class AiTopAddressItem
{
    [JsonPropertyName("address")]
    public string Address { get; set; } = "";

    [JsonPropertyName("confidence")]
    public int Confidence { get; set; }

    [JsonPropertyName("reason")]
    public string Reason { get; set; } = "";

    [JsonPropertyName("canModify")]
    public bool CanModify { get; set; }

    [JsonPropertyName("mayRollback")]
    public bool MayRollback { get; set; }

    [JsonPropertyName("isEncrypted")]
    public bool IsEncrypted { get; set; }
}

public class AiAddressFilterResult
{
    [JsonPropertyName("top3")]
    public List<AiTopAddressItem> Top3 { get; set; } = [];

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = "";
}

public class AiBreakpointAnalysisResult
{
    [JsonPropertyName("encryption")]
    public string Encryption { get; set; } = "";

    [JsonPropertyName("forwardFormula")]
    public string ForwardFormula { get; set; } = "";

    [JsonPropertyName("reverseFormula")]
    public string ReverseFormula { get; set; } = "";

    [JsonPropertyName("rootAddressHint")]
    public string RootAddressHint { get; set; } = "";

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = "";
}

public class AiDiagnosisResult
{
    [JsonPropertyName("diagnosis")]
    public string Diagnosis { get; set; } = "";

    [JsonPropertyName("recommendedApproach")]
    public string RecommendedApproach { get; set; } = "";

    [JsonPropertyName("pointerHint")]
    public string PointerHint { get; set; } = "";

    [JsonPropertyName("aobHint")]
    public string AobHint { get; set; } = "";

    [JsonPropertyName("luaSnippet")]
    public string LuaSnippet { get; set; } = "";

    [JsonPropertyName("risks")]
    public List<string> Risks { get; set; } = [];
}
