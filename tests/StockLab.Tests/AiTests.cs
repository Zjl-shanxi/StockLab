using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.IO;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>AI 分析与提示词组装。</summary>
public sealed class AiTests
{
    private static PortfolioSnapshot MakeSnapshot()
    {
        var bars = new List<Bar>();
        var start = new DateTime(2026, 1, 1);
        for (var i = 0; i < 60; i++)
        {
            bars.Add(new Bar(start.AddDays(i), 10 + i * 0.1, 10 + i * 0.1, 10 + i * 0.1, 10 + i * 0.1, 1000));
        }

        var series = new BarSeries { Symbol = "sh600519", Name = "贵州茅台", Bars = bars };
        var input = new HoldingInput { Symbol = "sh600519", Cost = 10, Shares = 1000 };
        var options = new PortfolioOptions { MaPeriod = 20, BuyDeviation = -5, SellDeviation = 5 };
        var holding = PortfolioService.Compute(input, series, options);

        return PortfolioSnapshot.Create(new[] { holding }, options, "测试");
    }

    [Fact]
    public void Prompt_ShouldContainHoldingsAndMovingAverages()
    {
        var snapshot = MakeSnapshot();
        var ma = new Dictionary<string, IReadOnlyDictionary<int, double?>>(StringComparer.OrdinalIgnoreCase)
        {
            ["sh600519"] = new Dictionary<int, double?> { [5] = 15.0, [10] = 14.5, [20] = 14.0, [60] = null },
        };

        var prompt = PortfolioPromptBuilder.Build(snapshot, ma);

        Assert.Contains("贵州茅台", prompt);
        Assert.Contains("MA5=15.00", prompt);
        Assert.Contains("MA20=14.00", prompt);
        Assert.Contains("不构成投资建议", prompt);
    }

    [Fact]
    public void Prompt_ShouldIncludeMarketOverviewAndTurnover()
    {
        var snapshot = MakeSnapshot();
        var overview = new MarketOverview
        {
            Indices = new[] { new IndexQuote("上证指数", "000001", 3667.76, 0.4, 8.35e11) },
            TotalAmount = 1.5e12,
            SectorUp = 42,
            SectorDown = 8,
            TopSectors = new[] { new SectorQuote("BK1", "横向通用软件", 5.14, 0, 0) },
            LimitUp = 85,
            LimitFailed = 21,
            MaxBoards = 5,
        };
        var turnover = new Dictionary<string, TurnoverInfo>(StringComparer.OrdinalIgnoreCase)
        {
            ["sh600519"] = new("sh600519", 0.19, 0.87),
        };

        var prompt = PortfolioPromptBuilder.Build(snapshot, null, null, null, null, overview, turnover);

        Assert.Contains("【大盘环境】", prompt);
        Assert.Contains("上证指数", prompt);
        Assert.Contains("两市成交额合计", prompt);
        Assert.Contains("【题材 / 板块】", prompt);
        Assert.Contains("涨停 85 家", prompt);
        Assert.Contains("【换手 / 量比】", prompt);
        Assert.Contains("换手 0.19%", prompt);
        Assert.Contains("必须引用上面给出的具体数字", prompt);
    }

    [Fact]
    public void Prompt_ShouldIncludeRiskMetricsWhenProvided()
    {
        var snapshot = MakeSnapshot();
        var risk = new RiskMetrics(250, DateTime.Today.AddDays(-365), DateTime.Today, 0.1, 0.1, 0.2, -0.3, 0.4, 0.9, 0.7);

        var prompt = PortfolioPromptBuilder.Build(snapshot, null, risk);

        Assert.Contains("最大回撤 -30.00%", prompt);
        Assert.Contains("夏普 0.40", prompt);
    }

    [Fact]
    public void BuildPayload_ShouldContainModelAndMessages()
    {
        var provider = new AiProviderSetting { Model = "deepseek-chat", Temperature = 0.3, MaxTokens = 900 };
        var payload = JsonNode.Parse(AiChatService.BuildPayload(provider, "系统", "用户"));

        Assert.Equal("deepseek-chat", payload!["model"]!.GetValue<string>());
        Assert.Equal(900, payload["max_tokens"]!.GetValue<int>());
        Assert.Equal(2, payload["messages"]!.AsArray().Count);
        Assert.Equal("用户", payload["messages"]![1]!["content"]!.GetValue<string>());
    }

    [Fact]
    public void ParseResponse_ShouldReadOpenAiShape()
    {
        const string json = "{\"choices\":[{\"message\":{\"content\":\"看多\"}}]}";
        Assert.Equal("看多", AiChatService.ParseResponse(json));
    }

    [Fact]
    public void AiSettings_ShouldRoundTripThroughStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jaseq-ai-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new StockLab.Core.Storage.SettingsStore(dir);
            var settings = new AppSettings();
            settings.Ai.MergeDefaults();
            var provider = settings.Ai.Providers.Single(p => p.Id == "opencode");
            provider.BaseUrl = "https://opencode.ai/zen/go/v1";
            provider.Model = "deepseek-v4.1-flash";
            provider.ApiKey = "sk-test";
            settings.Ai.ActiveId = "opencode";

            Assert.True(store.Save(settings));
            var loaded = store.Load();

            var restored = loaded.Ai.Providers.Single(p => p.Id == "opencode");
            Assert.Equal("https://opencode.ai/zen/go/v1", restored.BaseUrl);
            Assert.Equal("deepseek-v4.1-flash", restored.Model);
            Assert.Equal("sk-test", restored.ApiKey);
            Assert.Equal("opencode", loaded.Ai.ActiveId);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void DiscoverChatBaseUrl_ShouldReadModelApiBase()
    {
        const string catalog = "{\"data\":[{\"id\":\"deepseek-v4.1-flash\",\"api\":{\"chat-completions\":{\"base_url\":\"https://opencode.ai/inference/go/openai/v1\"}}},{\"id\":\"glm-5.3\",\"api\":{\"chat-completions\":{\"base_url\":\"https://opencode.ai/inference/go/openai/v1\"}}}]}";

        Assert.Equal("https://opencode.ai/inference/go/openai/v1", AiChatService.DiscoverChatBaseUrl(catalog, "deepseek-v4.1-flash"));
        Assert.Null(AiChatService.DiscoverChatBaseUrl(catalog, "not-there"));
        Assert.Null(AiChatService.DiscoverChatBaseUrl("oops", "x"));
    }

    [Fact]
    public void MergeDefaults_ShouldKeepLocalAndFillMissing()
    {
        var settings = new AiSettings
        {
            ActiveId = "custom",
            Providers = new List<AiProviderSetting>
            {
                new() { Id = "custom", Name = "公司网关", BaseUrl = "https://gw.example/v1", Model = "qwen", ApiKey = "sk-1" },
            },
        };

        settings.MergeDefaults();

        var mine = settings.Providers.Single(p => p.Id == "custom");
        Assert.Equal("https://gw.example/v1", mine.BaseUrl);
        Assert.Equal("sk-1", mine.ApiKey);
        Assert.Equal("custom", settings.ActiveId);
        Assert.Contains(settings.Providers, p => p.Id == "deepseek");
        Assert.Contains(settings.Providers, p => p.Id == "opencode");
    }

    [Fact]
    public void MergeDefaults_ShouldResetInvalidActiveId()
    {
        var settings = new AiSettings { ActiveId = "missing", Providers = new List<AiProviderSetting>() };
        settings.MergeDefaults();
        Assert.Contains(settings.Providers, p => p.Id == settings.ActiveId);
    }

    [Fact]
    public void BuildHeaders_ShouldFollowAuthMode()
    {
        var bearer = AiChatService.BuildHeaders(new AiProviderSetting { ApiKey = "k", AuthMode = "bearer" });
        Assert.Equal("Bearer k", bearer["Authorization"]);

        var xkey = AiChatService.BuildHeaders(new AiProviderSetting { ApiKey = "k", AuthMode = "x-api-key" });
        Assert.Equal("k", xkey["x-api-key"]);
        Assert.False(xkey.ContainsKey("Authorization"));

        var both = AiChatService.BuildHeaders(new AiProviderSetting { ApiKey = "k", AuthMode = "both", Headers = "X-Org: demo\nX-Trace: 1" });
        Assert.Equal("Bearer k", both["Authorization"]);
        Assert.Equal("k", both["x-api-key"]);
        Assert.Equal("demo", both["X-Org"]);
        Assert.Equal("1", both["X-Trace"]);

        var none = AiChatService.BuildHeaders(new AiProviderSetting { ApiKey = "k", AuthMode = "none" });
        Assert.Empty(none);
    }

    [Fact]
    public void NormalizeBaseUrl_ShouldStripChatPath()
    {
        Assert.Equal("https://opencode.ai/inference/openai/v1", AiChatService.NormalizeBaseUrl("https://opencode.ai/inference/openai/v1/chat/completions"));
        Assert.Equal("https://api.deepseek.com/v1", AiChatService.NormalizeBaseUrl("https://api.deepseek.com/v1/"));
    }

    [Fact]
    public void NormalizeModel_ShouldStripOpenCodePrefix()
    {
        Assert.Equal("deepseek-v4.1-flash", AiChatService.NormalizeModel("opencode/deepseek-v4.1-flash"));
        Assert.Equal("qwen-plus", AiChatService.NormalizeModel("qwen-plus"));
    }

    [Fact]
    public void Presets_ShouldIncludeOpenCode()
    {
        var presets = AiSettings.CreatePresets();
        var opencode = presets.Single(p => p.Id == "opencode");
        Assert.Equal("https://opencode.ai/zen/go/v1", opencode.BaseUrl);
    }

    [Fact]
    public void Presets_ShouldCoverFourProviders()
    {
        var presets = AiSettings.CreatePresets();
        Assert.Contains(presets, p => p.Id == "deepseek");
        Assert.Contains(presets, p => p.Id == "doubao");
        Assert.Contains(presets, p => p.Id == "qwen");
        Assert.Contains(presets, p => p.Id == "ollama");
    }
}