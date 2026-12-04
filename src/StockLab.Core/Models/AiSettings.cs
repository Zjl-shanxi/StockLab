// ********************************************
//  ClassName：       AiSettings.cs
//  CreateTime：      2026-12-02  12:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:26
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>一个大模型服务商配置（OpenAI 兼容协议）。</summary>
public sealed class AiProviderSetting
{
    /// <summary>标识：deepseek / doubao / qwen / ollama / custom。</summary>
    public string Id { get; set; } = "deepseek";

    /// <summary>显示名。</summary>
    public string Name { get; set; } = "DeepSeek";

    /// <summary>接口基地址，例如 https://api.deepseek.com/v1。</summary>
    public string BaseUrl { get; set; } = "https://api.deepseek.com/v1";

    /// <summary>API Key（Ollama 本地可留空）。</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>模型名，例如 deepseek-chat。</summary>
    public string Model { get; set; } = "deepseek-chat";

    /// <summary>温度。</summary>
    public double Temperature { get; set; } = 0.4d;

    /// <summary>请求超时（秒）；推理模型首字慢时可调大。</summary>
    public int TimeoutSeconds { get; set; } = 180;

    /// <summary>最大输出 token。</summary>
    public int MaxTokens { get; set; } = 1200;

    /// <summary>认证方式：bearer（默认）/ x-api-key / both / none。</summary>
    public string AuthMode { get; set; } = "bearer";

    /// <summary>额外请求头，每行一个 <c>Name: value</c>。</summary>
    public string Headers { get; set; } = string.Empty;

    /// <summary>是否启用。</summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>AI 分析相关配置。</summary>
public sealed class AiSettings
{
    /// <summary>可选服务商（含预设）。</summary>
    public List<AiProviderSetting> Providers { get; set; } = CreatePresets();

    /// <summary>当前使用的服务商 Id。</summary>
    public string ActiveId { get; set; } = "deepseek";

    /// <summary>是否启用 AI 分析。</summary>
    public bool Enabled { get; set; }

    /// <summary>系统提示词（可改）。</summary>
    public string SystemPrompt { get; set; } =
        "你是一名严谨的 A 股持仓分析助手。只基于用户给出的数据做判断，不要编造行情与新闻；"
        + "结论分点、给出可执行的观察项与风险提示，并明确说明不构成投资建议。";

    /// <summary>当前选中的服务商。</summary>
    public AiProviderSetting Active =>
        Providers.FirstOrDefault(p => string.Equals(p.Id, ActiveId, StringComparison.OrdinalIgnoreCase))
        ?? Providers.FirstOrDefault()
        ?? new AiProviderSetting();

    /// <summary>
    /// 合并默认预设：配置里已有的厂家原样保留（地址 / Key / 模型都不动），
    /// 缺的预设补进来，ActiveId 失效时回落到第一个可用项。
    /// </summary>
    public void MergeDefaults()
    {
        Providers ??= new List<AiProviderSetting>();

        foreach (var preset in CreatePresets())
        {
            if (!Providers.Any(p => string.Equals(p.Id, preset.Id, StringComparison.OrdinalIgnoreCase)))
            {
                Providers.Add(preset);
            }
        }

        foreach (var provider in Providers)
        {
            provider.BaseUrl ??= string.Empty;
            provider.ApiKey ??= string.Empty;
            provider.Model ??= string.Empty;
            provider.Name ??= provider.Id;
            if (string.IsNullOrWhiteSpace(provider.AuthMode))
            {
                provider.AuthMode = "bearer";
            }
        }

        if (string.IsNullOrWhiteSpace(ActiveId)
            || !Providers.Any(p => string.Equals(p.Id, ActiveId, StringComparison.OrdinalIgnoreCase)))
        {
            ActiveId = Providers[0].Id;
        }
    }

    /// <summary>预设清单。</summary>
    public static List<AiProviderSetting> CreatePresets() => new()
    {
        new AiProviderSetting
        {
            Id = "deepseek",
            Name = "DeepSeek",
            BaseUrl = "https://api.deepseek.com/v1",
            Model = "deepseek-chat",
            MaxTokens = 1600,
        },
        new AiProviderSetting
        {
            Id = "doubao",
            Name = "豆包 · 火山方舟",
            BaseUrl = "https://ark.cn-beijing.volces.com/api/v3",
            Model = "doubao-1-5-pro-32k-250115",
        },
        new AiProviderSetting
        {
            Id = "qwen",
            Name = "通义千问",
            BaseUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1",
            Model = "qwen-plus",
        },
        new AiProviderSetting
        {
            Id = "ollama",
            Name = "Ollama 本地",
            BaseUrl = "http://127.0.0.1:11434/v1",
            Model = "qwen2.5:7b",
            ApiKey = "ollama",
        },
        new AiProviderSetting
        {
            Id = "opencode",
            Name = "OpenCode Zen Go",
            BaseUrl = "https://opencode.ai/zen/go/v1",
            Model = "deepseek-v4.1-flash",
            MaxTokens = 1600,
        },
        new AiProviderSetting
        {
            Id = "custom",
            Name = "自定义（OpenAI 兼容）",
            BaseUrl = "https://api.openai.com/v1",
            Model = "gpt-4o-mini",
        },
    };
}
