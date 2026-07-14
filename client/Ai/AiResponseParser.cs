using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameMemTool.Ai;

public static class AiResponseParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static string ExtractJson(string content)
    {
        content = content.Trim();
        if (content.StartsWith("```"))
        {
            var match = Regex.Match(content, @"```(?:json)?\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
            if (match.Success)
                return match.Groups[1].Value.Trim();
        }
        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        if (start >= 0 && end > start)
            return content[start..(end + 1)];
        return content;
    }

    public static bool TryParseAddressFilter(string content, out AiAddressFilterResult? result, out string rawFallback)
    {
        rawFallback = content;
        try
        {
            result = JsonSerializer.Deserialize<AiAddressFilterResult>(ExtractJson(content), JsonOptions);
            return result?.Top3?.Count > 0;
        }
        catch
        {
            result = null;
            return false;
        }
    }

    public static bool TryParseBreakpointAnalysis(string content, out AiBreakpointAnalysisResult? result, out string rawFallback)
    {
        rawFallback = content;
        try
        {
            result = JsonSerializer.Deserialize<AiBreakpointAnalysisResult>(ExtractJson(content), JsonOptions);
            return result != null && (!string.IsNullOrWhiteSpace(result.Summary) ||
                                      !string.IsNullOrWhiteSpace(result.Encryption));
        }
        catch
        {
            result = null;
            return false;
        }
    }

    public static bool TryParseDiagnosis(string content, out AiDiagnosisResult? result, out string rawFallback)
    {
        rawFallback = content;
        try
        {
            result = JsonSerializer.Deserialize<AiDiagnosisResult>(ExtractJson(content), JsonOptions);
            return result != null && (!string.IsNullOrWhiteSpace(result.Diagnosis) ||
                                      !string.IsNullOrWhiteSpace(result.RecommendedApproach));
        }
        catch
        {
            result = null;
            return false;
        }
    }

    public static bool TryParseAddress(string text, out ulong addr)
    {
        addr = 0;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            text = text[2..];
        var hexPart = text.Split([' ', ',', ';', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(s => s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                                 Regex.IsMatch(s, @"^[0-9A-Fa-f]+$"));
        if (hexPart == null) return false;
        if (hexPart.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            hexPart = hexPart[2..];
        return ulong.TryParse(hexPart, System.Globalization.NumberStyles.HexNumber, null, out addr);
    }
}
