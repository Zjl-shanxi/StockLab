// ********************************************
//  ClassName：       AiChatService.cs
//  CreateTime：      2026-12-02  12:22
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:30
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>AI 调用结果。</summary>
public sealed record AiChatResult(bool Ok, string Text, string? Error, long LatencyMs);

/// <summary>
/// OpenAI 兼容的对话接口客户端：DeepSeek / 豆包（火山方舟）/ 通义千问 / Ollama 都是同一套
/// <c>POST {baseUrl}/chat/completions</c>，只是 baseUrl、模型名与 Key 不同。
/// </summary>
public sealed class AiChatService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("JaSeq/1.0");
        return client;
    }

    /// <summary>
    /// 归一化接口地址：用户常把完整的 /chat/completions 粘进来，
    /// 这里去掉尾部路径，避免拼出 /chat/completions/chat/completions。
    /// </summary>
    public static string NormalizeBaseUrl(string? baseUrl)
    {
        var url = (baseUrl ?? string.Empty).Trim().TrimEnd('/');
        foreach (var suffix in new[] { "/chat/completions", "/responses", "/completions" })
        {
            if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                url = url[..^suffix.Length];
                break;
            }
        }

        return url;
    }

    /// <summary>
    /// 从 {base}/models 目录里查出该模型真正的 chat-completions 地址。
    /// 有的网关（如 OpenCode Zen）目录地址与推理地址不同，这一步能自动纠正 400/404。
    /// </summary>
    public static string? DiscoverChatBaseUrl(string modelsJson, string model)
    {
        try
        {
            var node = JsonNode.Parse(modelsJson);
            if (node?["data"] is not JsonArray data)
            {
                return null;
            }

            var plain = NormalizeModel(model);
            foreach (var item in data)
            {
                var id = item?["id"]?.GetValue<string>();
                if (id is null)
                {
                    continue;
                }

                if (!string.Equals(id, plain, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(id, model, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var api = item?["api"];
                var baseUrl = api?["chat-completions"]?["base_url"]?.GetValue<string>()
                    ?? api?["chat_completions"]?["base_url"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(baseUrl))
                {
                    return NormalizeBaseUrl(baseUrl);
                }
            }

            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }
    /// <summary>归一化模型名：OpenCode 的配置写法是 opencode/&lt;id&gt;，直连 API 要去掉前缀。</summary>
    public static string NormalizeModel(string? model)
    {
        var value = (model ?? string.Empty).Trim();
        const string prefix = "opencode/";
        return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? value[prefix.Length..] : value;
    }

    /// <summary>组装请求体（单独暴露，便于单元测试）。</summary>
    public static string BuildPayload(AiProviderSetting provider, string systemPrompt, string userPrompt, string? model = null)
    {
        var payload = new JsonObject
        {
            ["model"] = model ?? NormalizeModel(provider.Model),
            ["temperature"] = provider.Temperature,
            ["max_tokens"] = provider.MaxTokens,
            ["stream"] = false,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = systemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = userPrompt },
            },
        };

        return payload.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    /// <summary>解析响应，取第一条 message.content。</summary>
    public static string? ParseResponse(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            var content = node?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(content))
            {
                return content;
            }

            // Ollama 原生 /api/chat 返回 message.content
            return node?["message"]?["content"]?.GetValue<string>();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>按配置的认证方式与自定义头，组装请求头（便于单测与排查 401）。</summary>
    public static Dictionary<string, string> BuildHeaders(AiProviderSetting provider)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var key = provider.ApiKey?.Trim() ?? string.Empty;
        var mode = (provider.AuthMode ?? "bearer").Trim().ToLowerInvariant();

        if (key.Length > 0)
        {
            if (mode is "bearer" or "both")
            {
                headers["Authorization"] = "Bearer " + key;
            }

            if (mode is "x-api-key" or "both" or "apikey")
            {
                headers["x-api-key"] = key;
                headers["api-key"] = key;
            }
        }

        // OpenCode 网关要求带 x-opencode-session，否则 400（实测：缺这个头 → 400，带上 → 200）
        var host = NormalizeBaseUrl(provider.BaseUrl);
        if (host.Contains("opencode.ai", StringComparison.OrdinalIgnoreCase)
            && !headers.ContainsKey("x-opencode-session"))
        {
            headers["x-opencode-session"] = "jaseq-session-01";
        }

        if (!string.IsNullOrWhiteSpace(provider.Headers))
        {
            foreach (var line in provider.Headers.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var colon = line.IndexOf(':');
                if (colon > 0)
                {
                    headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }
            }
        }

        return headers;
    }

    /// <summary>发起一次对话。</summary>
    public async Task<AiChatResult> CompleteAsync(
        AiProviderSetting provider,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        var watch = System.Diagnostics.Stopwatch.StartNew();

        if (string.IsNullOrWhiteSpace(provider.BaseUrl))
        {
            return new AiChatResult(false, string.Empty, "未配置接口地址", 0);
        }

        if (string.IsNullOrWhiteSpace(provider.Model))
        {
            return new AiChatResult(false, string.Empty, "未配置模型", 0);
        }

        var baseUrl = NormalizeBaseUrl(provider.BaseUrl);
        var baseModel = provider.Model?.Trim() ?? string.Empty;
        var plain = NormalizeModel(baseModel);

        // 不同网关对「模型名要不要带 opencode/ 前缀」「路径要不要 /chat/completions」要求不同，
        // 这里按候选组合依次尝试：先按用户填的原样，再试常见变体。
        var models = new List<string> { baseModel };
        foreach (var candidate in new[] { plain, "opencode/" + plain, "models/" + plain })
        {
            if (!string.IsNullOrWhiteSpace(candidate) && !models.Contains(candidate))
            {
                models.Add(candidate);
            }
        }

        var paths = new List<string> { "/chat/completions", string.Empty };
        var errors = new List<string>();
        string? lastBody = null;
        var lastStatus = 0;

        foreach (var path in paths)
        {
            foreach (var model in models)
            {
                var url = baseUrl + path;
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(
                            BuildPayload(provider, systemPrompt, userPrompt, model),
                            Encoding.UTF8,
                            "application/json"),
                    };

                    foreach (var (name, value) in BuildHeaders(provider))
                    {
                        request.Headers.TryAddWithoutValidation(name, value);
                    }

                    using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    lastBody = body;
                    lastStatus = (int)response.StatusCode;

                    if (response.IsSuccessStatusCode)
                    {
                        watch.Stop();
                        var ok = ParseResponse(body);
                        if (ok is not null)
                        {
                            return new AiChatResult(true, ok, null, watch.ElapsedMilliseconds);
                        }

                        errors.Add($"{url} model={model}：响应无内容");
                        continue;
                    }

                    var brief = body.Length > 200 ? body[..200] : body;
                    errors.Add($"{url} model={model} → HTTP {lastStatus}：{brief}");

                    // 401/403 换模型或路径都没用，直接结束
                    if (lastStatus is 401 or 403)
                    {
                        watch.Stop();
                        var hint = provider.AuthMode == "bearer"
                            ? "（可把认证方式改成 both / x-api-key 再试）"
                            : string.Empty;
                        return new AiChatResult(false, string.Empty,
                            $"HTTP {lastStatus}：{brief}{hint}｜请求 {url}｜模型 {model}｜认证 {provider.AuthMode}", watch.ElapsedMilliseconds);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    errors.Add($"{url} model={model}：{ex.Message}");
                }
            }
        }

        watch.Stop();
        var summary = errors.Count > 0 ? string.Join(" ｜ ", errors.Take(4)) : "未知错误";
        return new AiChatResult(false, string.Empty,
            $"尝试了 {models.Count * paths.Count} 种组合均失败：{summary}｜上次响应：{Trim(lastBody, 200)}", watch.ElapsedMilliseconds);
    }

    private static string Trim(string? text, int max) =>
        string.IsNullOrEmpty(text) ? "（空）" : (text.Length <= max ? text : text[..max] + "…");

    /// <summary>
    /// 流式对话：<c>stream=true</c>，边走边回调增量文本。
    /// 好处是长回答不会撞上 120 秒整包超时，界面也能实时看到输出。
    /// </summary>
    public async Task<AiChatResult> CompleteStreamingAsync(
        AiProviderSetting provider,
        string systemPrompt,
        string userPrompt,
        Action<string>? onDelta = null,
        CancellationToken cancellationToken = default)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var baseUrl = NormalizeBaseUrl(provider.BaseUrl);
        var model = provider.Model?.Trim() ?? string.Empty;
        var url = baseUrl + "/chat/completions";

        var timeout = TimeSpan.FromSeconds(provider.TimeoutSeconds > 0 ? provider.TimeoutSeconds : 180);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(
                    BuildStreamPayload(provider, systemPrompt, userPrompt, model),
                    Encoding.UTF8,
                    "application/json"),
            };

            foreach (var (name, value) in BuildHeaders(provider))
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await Http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                watch.Stop();
                var brief = body.Length > 240 ? body[..240] : body;
                return new AiChatResult(false, string.Empty,
                    $"HTTP {(int)response.StatusCode}：{brief}｜请求 {url}｜模型 {model}｜认证 {provider.AuthMode}",
                    watch.ElapsedMilliseconds);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var text = new StringBuilder();
            while (!reader.EndOfStream)
            {
                var line = await reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var payload = line[5..].Trim();
                if (payload == "[DONE]")
                {
                    break;
                }

                var delta = ParseStreamDelta(payload);
                if (string.IsNullOrEmpty(delta))
                {
                    continue;
                }

                text.Append(delta);
                onDelta?.Invoke(delta);
            }

            watch.Stop();
            return text.Length == 0
                ? new AiChatResult(false, string.Empty, "流式响应里没有内容", watch.ElapsedMilliseconds)
                : new AiChatResult(true, text.ToString(), null, watch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            watch.Stop();
            return new AiChatResult(false, string.Empty,
                $"超过 {timeout.TotalSeconds:0} 秒仍未完成：推理模型首字可能较慢，可在设置里调大超时，或换更快的模型",
                watch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            watch.Stop();
            return new AiChatResult(false, string.Empty, ex.Message, watch.ElapsedMilliseconds);
        }
    }

    /// <summary>流式请求体。</summary>
    public static string BuildStreamPayload(AiProviderSetting provider, string systemPrompt, string userPrompt, string? model = null)
    {
        var payload = new JsonObject
        {
            ["model"] = model ?? NormalizeModel(provider.Model),
            ["temperature"] = provider.Temperature,
            ["max_tokens"] = provider.MaxTokens,
            ["stream"] = true,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = systemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = userPrompt },
            },
        };

        return payload.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    /// <summary>解析一条 SSE 增量。</summary>
    public static string? ParseStreamDelta(string payload)
    {
        try
        {
            var node = JsonNode.Parse(payload);
            return node?["choices"]?[0]?["delta"]?["content"]?.GetValue<string>();
        }
        catch (JsonException)
        {
            return null;
        }
    }
    /// <summary>多轮流式对话：把完整消息列表发出去，边收边回调。</summary>
    public async Task<AiChatResult> CompleteChatStreamingAsync(
        AiProviderSetting provider,
        IReadOnlyList<AiChatMessage> messages,
        Action<string>? onDelta = null,
        CancellationToken cancellationToken = default)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var baseUrl = NormalizeBaseUrl(provider.BaseUrl);
        var model = provider.Model?.Trim() ?? string.Empty;
        var url = baseUrl + "/chat/completions";
        var timeout = TimeSpan.FromSeconds(provider.TimeoutSeconds > 0 ? provider.TimeoutSeconds : 180);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        var payload = new JsonObject
        {
            ["model"] = model,
            ["temperature"] = provider.Temperature,
            ["max_tokens"] = provider.MaxTokens,
            ["stream"] = true,
            ["messages"] = BuildMessages(messages),
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
            };

            foreach (var (name, value) in BuildHeaders(provider))
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await Http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                watch.Stop();
                var brief = body.Length > 240 ? body[..240] : body;
                return new AiChatResult(false, string.Empty,
                    $"HTTP {(int)response.StatusCode}：{brief}｜请求 {url}｜模型 {model}", watch.ElapsedMilliseconds);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var text = new StringBuilder();
            while (!reader.EndOfStream)
            {
                var line = await reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var data = line[5..].Trim();
                if (data == "[DONE]")
                {
                    break;
                }

                var delta = ParseStreamDelta(data);
                if (string.IsNullOrEmpty(delta))
                {
                    continue;
                }

                text.Append(delta);
                onDelta?.Invoke(delta);
            }

            watch.Stop();
            return text.Length == 0
                ? new AiChatResult(false, string.Empty, "流式响应里没有内容", watch.ElapsedMilliseconds)
                : new AiChatResult(true, text.ToString(), null, watch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            watch.Stop();
            return new AiChatResult(false, string.Empty,
                $"超过 {timeout.TotalSeconds:0} 秒仍未完成：可调大超时或换更快的模型", watch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            watch.Stop();
            return new AiChatResult(false, string.Empty, ex.Message, watch.ElapsedMilliseconds);
        }
    }

    /// <summary>把消息列表转成 JSON 数组。</summary>
    public static JsonArray BuildMessages(IReadOnlyList<AiChatMessage> messages)
    {
        var array = new JsonArray();
        foreach (var message in messages)
        {
            if (string.IsNullOrWhiteSpace(message.Content))
            {
                continue;
            }

            array.Add(new JsonObject
            {
                ["role"] = message.Role,
                ["content"] = message.Content,
            });
        }

        return array;
    }
    /// <summary>
    /// 图片识别（多模态）：把 base64 图片与提示词一起发给模型，返回纯文本。
    /// 用于「持仓截图 → 识别成本与数量」这类任务。
    /// </summary>
    public async Task<AiChatResult> CompleteVisionAsync(
        AiProviderSetting provider,
        string prompt,
        string imageBase64,
        string mimeType = "image/png",
        CancellationToken cancellationToken = default)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var baseUrl = NormalizeBaseUrl(provider.BaseUrl);
        var model = provider.Model?.Trim() ?? string.Empty;
        var url = baseUrl + "/chat/completions";
        var timeout = TimeSpan.FromSeconds(provider.TimeoutSeconds > 0 ? provider.TimeoutSeconds : 180);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);

        var dataUrl = imageBase64.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            ? imageBase64
            : $"data:{mimeType};base64,{imageBase64}";

        var payload = new JsonObject
        {
            ["model"] = model,
            ["temperature"] = 0.1,
            ["max_tokens"] = provider.MaxTokens,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray
                    {
                        new JsonObject { ["type"] = "text", ["text"] = prompt },
                        new JsonObject
                        {
                            ["type"] = "image_url",
                            ["image_url"] = new JsonObject { ["url"] = dataUrl },
                        },
                    },
                },
            },
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
            };

            foreach (var (name, value) in BuildHeaders(provider))
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await Http.SendAsync(request, cts.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            watch.Stop();

            if (!response.IsSuccessStatusCode)
            {
                var brief = body.Length > 240 ? body[..240] : body;
                return new AiChatResult(false, string.Empty,
                    $"HTTP {(int)response.StatusCode}：{brief}｜模型 {model}（若提示不支持图片，请换多模态模型，如 qwen-vl / doubao-vision / gpt-4o）",
                    watch.ElapsedMilliseconds);
            }

            var text = ParseResponse(body);
            return text is null
                ? new AiChatResult(false, string.Empty, "响应里没有内容", watch.ElapsedMilliseconds)
                : new AiChatResult(true, text, null, watch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            watch.Stop();
            return new AiChatResult(false, string.Empty, $"超过 {timeout.TotalSeconds:0} 秒仍未返回", watch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            watch.Stop();
            return new AiChatResult(false, string.Empty, ex.Message, watch.ElapsedMilliseconds);
        }
    }
    /// <summary>测试连通性：发一句很短的问候。</summary>
    public Task<AiChatResult> TestAsync(AiProviderSetting provider, CancellationToken cancellationToken = default)
        => CompleteAsync(provider, "你是连通性测试助手，只回答两个字：可用。", "测试", cancellationToken);
}
