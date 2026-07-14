using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using GameMemTool.Services;

namespace GameMemTool.Ai;

public class DeepSeekClient : IDisposable
{
    private HttpClient? _http;
    private SocketsHttpHandler? _handler;
    private string _proxyKey = "\0";

    public async Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        var messages = new List<ChatMessageDto>
        {
            new() { Role = "system", Content = systemPrompt },
            new() { Role = "user", Content = userPrompt }
        };
        var result = await ChatWithToolsAsync(systemPrompt, messages, null, ct).ConfigureAwait(false);
        return result.Content ?? "";
    }

    public Task<ChatCompletionResult> ChatWithToolsAsync(
        string systemPrompt,
        IList<ChatMessageDto> messages,
        object[]? tools,
        CancellationToken ct = default) =>
        ChatWithToolsAsync(systemPrompt, messages, tools, AiConfigStorage.Load(), ct);

    public static string FormatRequestError(Exception ex, string? configuredProxy = null, bool forChat = false)
    {
        if (ex is InvalidOperationException ioe && !IsNetworkRelated(ioe))
            return ioe.Message;

        var detail = CollectExceptionMessages(ex);
        if (string.IsNullOrWhiteSpace(detail))
            detail = ex.Message;

        if (IsTimeout(ex))
        {
            var sb = new StringBuilder("请求超时（DeepSeek 响应过慢或网络不稳定）。");
            sb.AppendLine();
            sb.Append("可稍后重试、缩短问题，或在 AI 设置中检查网络/代理。");
            return sb.ToString().TrimEnd();
        }

        if (!IsNetworkRelated(ex))
            return string.IsNullOrWhiteSpace(detail) ? ex.Message : detail;

        var hasProxy = !string.IsNullOrWhiteSpace(configuredProxy);
        var sb2 = new StringBuilder();
        sb2.Append(hasProxy ? "通过代理连接失败" : "直连 DeepSeek 失败");
        if (!string.IsNullOrWhiteSpace(detail))
            sb2.Append(": ").Append(detail.Trim());

        sb2.AppendLine();
        sb2.Append("本程序以管理员运行，VPN/系统代理不会自动生效。");

        if (ContainsSslHint(detail))
        {
            sb2.AppendLine();
            sb2.Append("SSL/TLS 解密失败：请检查系统时间；Clash 中对 api.deepseek.com 关闭 HTTPS 嗅探/MITM。");
        }
        else if (hasProxy)
        {
            sb2.AppendLine();
            if (forChat)
                sb2.Append($"当前代理: {configuredProxy}。请在「工具 → AI 设置」更换或点「测试（使用代理）」。");
            else
                sb2.Append("请检查代理地址与端口，或使用「测试（使用代理）」按钮。");
        }
        else
        {
            sb2.AppendLine();
            sb2.Append("无 Clash 时可留空代理并重试；若直连不稳定，可填 http://127.0.0.1:7890。");
            sb2.AppendLine();
            sb2.Append("请用 AI 设置中的「测试（无代理）」确认当前网络能否访问 api.deepseek.com。");
        }

        return sb2.ToString().TrimEnd();
    }

    public void ResetConnection() => ResetHttpClient();

    public Task<string> TestConnectionAsync(CancellationToken ct = default) =>
        TestConnectionAsync(useProxyFromConfig: true, ct);

    public async Task<string> TestConnectionAsync(bool useProxyFromConfig, CancellationToken ct = default)
    {
        var cfg = AiConfigStorage.Load();
        var testCfg = CloneConfigForTest(cfg, useProxyFromConfig);
        ResetHttpClient();
        var messages = new List<ChatMessageDto>
        {
            new() { Role = "user", Content = "Reply with exactly: OK" }
        };
        var result = await ChatWithToolsAsync(
            "You are a helpful assistant.", messages, null, testCfg, ct).ConfigureAwait(false);
        return result.Content ?? "";
    }

    public void Dispose()
    {
        _http?.Dispose();
        _handler?.Dispose();
    }

    private async Task<ChatCompletionResult> ChatWithToolsAsync(
        string systemPrompt,
        IList<ChatMessageDto> messages,
        object[]? tools,
        AiConfig cfg,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(cfg.ApiKey))
            throw new InvalidOperationException("未配置 DeepSeek API Key，请在「工具 → AI 设置」中填写。");

        var url = cfg.BaseUrl.TrimEnd('/') + "/chat/completions";
        var apiMessages = new List<object> { new { role = "system", content = systemPrompt } };
        foreach (var m in messages)
        {
            if (m.Role == "tool")
            {
                apiMessages.Add(new { role = "tool", tool_call_id = m.ToolCallId, content = m.Content ?? "" });
                continue;
            }
            if (m.ToolCalls is { Count: > 0 })
            {
                apiMessages.Add(new
                {
                    role = "assistant",
                    content = m.Content,
                    tool_calls = m.ToolCalls.Select(tc => new
                    {
                        id = tc.Id,
                        type = tc.Type,
                        function = new { name = tc.Function.Name, arguments = tc.Function.Arguments }
                    })
                });
            }
            else
            {
                apiMessages.Add(new { role = m.Role, content = m.Content ?? "" });
            }
        }

        var bodyDict = new Dictionary<string, object>
        {
            ["model"] = string.IsNullOrWhiteSpace(cfg.Model) ? "deepseek-chat" : cfg.Model,
            ["messages"] = apiMessages,
            ["temperature"] = 0.2
        };
        if (tools is { Length: > 0 })
            bodyDict["tools"] = tools;

        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey.Trim());
        req.Content = new StringContent(JsonSerializer.Serialize(bodyDict), Encoding.UTF8, "application/json");

        HttpResponseMessage resp;
        try
        {
            resp = await GetHttpClient(cfg).SendAsync(req, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException(FormatRequestError(ex, cfg.ProxyUrl));
        }

        using (resp)
        {
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                    throw new InvalidOperationException("API Key 无效 (401)，请检查 AI 设置。");
                if ((int)resp.StatusCode == 429)
                    throw new InvalidOperationException("请求过于频繁 (429)，请稍后重试。");
                throw new InvalidOperationException($"DeepSeek 请求失败 ({(int)resp.StatusCode}): {json}");
            }

            using var doc = JsonDocument.Parse(json);
            var choice = doc.RootElement.GetProperty("choices")[0];
            var message = choice.GetProperty("message");
            var finishReason = choice.TryGetProperty("finish_reason", out var fr) ? fr.GetString() ?? "" : "";

            var result = new ChatCompletionResult { FinishReason = finishReason };
            if (message.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String)
                result.Content = contentEl.GetString();

            if (message.TryGetProperty("tool_calls", out var tcArr) && tcArr.ValueKind == JsonValueKind.Array)
            {
                result.ToolCalls = [];
                foreach (var tc in tcArr.EnumerateArray())
                {
                    result.ToolCalls.Add(new ToolCallDto
                    {
                        Id = tc.GetProperty("id").GetString() ?? "",
                        Type = tc.TryGetProperty("type", out var t) ? t.GetString() ?? "function" : "function",
                        Function = new ToolFunctionCallDto
                        {
                            Name = tc.GetProperty("function").GetProperty("name").GetString() ?? "",
                            Arguments = tc.GetProperty("function").GetProperty("arguments").GetString() ?? "{}"
                        }
                    });
                }
            }
            return result;
        }
    }

    private static AiConfig CloneConfigForTest(AiConfig cfg, bool useProxyFromConfig) => new()
    {
        ApiKey = cfg.ApiKey,
        Model = cfg.Model,
        BaseUrl = cfg.BaseUrl,
        ProxyUrl = useProxyFromConfig ? cfg.ProxyUrl : "",
        MaxFoundSamples = cfg.MaxFoundSamples,
        MaxToolRounds = cfg.MaxToolRounds,
        UseTwoPhasePlan = cfg.UseTwoPhasePlan
    };

    private void ResetHttpClient()
    {
        _http?.Dispose();
        _handler?.Dispose();
        _http = null;
        _handler = null;
        _proxyKey = "\0";
    }

    private HttpClient GetHttpClient(AiConfig cfg)
    {
        var proxyKey = (cfg.ProxyUrl ?? "").Trim();
        if (_http != null && _proxyKey == proxyKey)
            return _http;

        _http?.Dispose();
        _handler?.Dispose();
        (_handler, _http) = CreateHttpClient(cfg);
        _proxyKey = proxyKey;
        return _http;
    }

    private static (SocketsHttpHandler Handler, HttpClient Client) CreateHttpClient(AiConfig cfg)
    {
        IWebProxy? proxy = null;
        var proxyUrl = (cfg.ProxyUrl ?? "").Trim();
        if (!string.IsNullOrEmpty(proxyUrl))
            proxy = new WebProxy(proxyUrl);

        var handler = new SocketsHttpHandler
        {
            UseProxy = proxy != null,
            Proxy = proxy,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(30)
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(120) };
        return (handler, client);
    }

    private static bool IsTimeout(Exception ex)
    {
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is TaskCanceledException)
                return true;
        }
        return ex.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase)
               || ex.Message.Contains("timed out", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNetworkRelated(Exception ex)
    {
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is HttpRequestException or IOException or SocketException)
                return true;
            if (cur is AuthenticationException)
                return true;
        }
        return ex.Message.Contains("sending the request", StringComparison.OrdinalIgnoreCase)
               || ex.Message.Contains("SSL", StringComparison.OrdinalIgnoreCase)
               || ex.Message.Contains("TLS", StringComparison.OrdinalIgnoreCase)
               || ex.Message.Contains("decryption", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsSslHint(string text) =>
        text.Contains("SSL", StringComparison.OrdinalIgnoreCase)
        || text.Contains("TLS", StringComparison.OrdinalIgnoreCase)
        || text.Contains("certificate", StringComparison.OrdinalIgnoreCase)
        || text.Contains("decryption", StringComparison.OrdinalIgnoreCase)
        || text.Contains("signature", StringComparison.OrdinalIgnoreCase)
        || text.Contains("Authentication failed", StringComparison.OrdinalIgnoreCase)
        || text.Contains("签名", StringComparison.OrdinalIgnoreCase);

    private static string CollectExceptionMessages(Exception ex)
    {
        var parts = new List<string>();
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (!string.IsNullOrWhiteSpace(cur.Message)
                && cur.Message != "An error occurred while sending the request."
                && !parts.Contains(cur.Message))
            {
                parts.Add(cur.Message);
            }
        }
        return string.Join(" → ", parts);
    }
}
