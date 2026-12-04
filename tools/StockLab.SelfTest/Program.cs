// ********************************************
//  ClassName：       Program.cs
//  CreateTime：      2026-11-30  20:14
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:18
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Reflection;
using StockLab.Core.Data;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

// 反射式测试运行器：不依赖 VSTest / testhost，适合 CI、受限环境或无 IDE 的机器做冒烟验证。
// 用法：
//   dotnet run --project tools/StockLab.SelfTest              # 跑全部单元测试
//   dotnet run --project tools/StockLab.SelfTest -- --live    # 联网实测各数据平台

// AI 连通性自检：dotsx run --project tools/StockLab.SelfTest -- --ai
// 读出环境变量里的 Key / 地址 / 模型，用与界面完全相同的 AiChatService 发一次请求。
if (args.Contains("--ai", StringComparer.OrdinalIgnoreCase))
{
    var selfCheckKey = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_KEY") ?? string.Empty;
    var selfCheckBase = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_BASE") ?? "https://opencode.ai/zen/go/v1";
    var selfCheckModel = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_MODEL") ?? "deepseek-v4.1-flash";

    Console.WriteLine($"AI 自检：{selfCheckModel} @ {selfCheckBase}（Key 长度 {selfCheckKey.Length}）");
    var selfCheckProvider = new AiProviderSetting
    {
        Id = "opencode",
        Name = "OpenCode Go",
        BaseUrl = selfCheckBase,
        Model = selfCheckModel,
        ApiKey = selfCheckKey,
        AuthMode = "bearer",
    };

    var headers = AiChatService.BuildHeaders(selfCheckProvider);
    Console.WriteLine("请求头：" + string.Join(", ", headers.Keys));

    var result = await new AiChatService().TestAsync(selfCheckProvider).ConfigureAwait(false);
    Console.WriteLine(result.Ok
        ? $"[通过] {result.LatencyMs}ms → {result.Text.Trim()}"
        : $"[失败] {result.Error}");
    return result.Ok ? 0 : 1;
}

// 图片识别自检：dotnet run --project tools/StockLab.SelfTest -- --vision <图片路径>
if (args.Contains("--vision", StringComparer.OrdinalIgnoreCase))
{
    var path = args.SkipWhile(a => !string.Equals(a, "--vision", StringComparison.OrdinalIgnoreCase)).Skip(1).FirstOrDefault();
    var visionKey = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_KEY") ?? string.Empty;
    var visionBase = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_BASE") ?? "https://opencode.ai/zen/go/v1";
    var visionModel = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_MODEL") ?? "deepseek-v4.1-flash";

    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
    {
        Console.WriteLine("用法：--vision <图片路径>");
        return 2;
    }

    var bytes = File.ReadAllBytes(path);
    var provider = new StockLab.Core.Models.AiProviderSetting
    {
        Id = "opencode",
        Name = "OpenCode Go",
        BaseUrl = visionBase,
        Model = visionModel,
        ApiKey = visionKey,
        AuthMode = "bearer",
        TimeoutSeconds = 180,
        MaxTokens = 900,
    };

    Console.WriteLine($"图片识别自检：{System.IO.Path.GetFileName(path)}（{bytes.Length} 字节）· {visionModel}");
    var outcome = await new StockLab.Core.Services.AiChatService()
        .CompleteVisionAsync(provider, StockLab.Core.Services.HoldingImportParser.Prompt, Convert.ToBase64String(bytes))
        .ConfigureAwait(false);

    if (!outcome.Ok)
    {
        Console.WriteLine("[失败] " + outcome.Error);
        return 1;
    }

    Console.WriteLine("[模型原文] " + outcome.Text.Trim().Replace("\n", " "));
    var parsed = StockLab.Core.Services.HoldingImportParser.Parse(outcome.Text);
    Console.WriteLine($"[解析] {parsed.Count} 条");
    foreach (var item in parsed)
    {
        Console.WriteLine($"  {item.Symbol} {item.Name} 成本={item.Cost} 数量={item.Shares}");
    }

    return parsed.Count > 0 ? 0 : 1;
}
if (args.Contains("--live", StringComparer.OrdinalIgnoreCase))
{
    return await RunLiveSmokeAsync().ConfigureAwait(false);
}

var assembly = typeof(StockLab.Tests.DeviationBacktesterTests).Assembly;
var total = 0;
var failed = 0;

Console.WriteLine($"运行测试程序集：{assembly.GetName().Name}");
Console.WriteLine(new string('-', 72));

foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
{
    if (!type.IsClass || type.IsAbstract)
    {
        continue;
    }

    var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .Where(m => m.GetCustomAttribute<FactAttribute>() is not null)
        .OrderBy(m => m.Name, StringComparer.Ordinal)
        .ToList();

    if (methods.Count == 0)
    {
        continue;
    }

    foreach (var method in methods)
    {
        foreach (var arguments in BuildArgumentRows(method))
        {
            total++;
            var name = $"{type.Name}.{method.Name}";
            if (arguments.Length > 0)
            {
                name += "(" + string.Join(", ", arguments.Select(a => a?.ToString() ?? "null")) + ")";
            }

            try
            {
                var instance = Activator.CreateInstance(type);
                var result = method.Invoke(instance, arguments);

                switch (result)
                {
                    case Task task:
                        await task.ConfigureAwait(false);
                        break;
                    case ValueTask valueTask:
                        await valueTask.ConfigureAwait(false);
                        break;
                }

                Console.WriteLine($"  [通过] {name}");
            }
            catch (Exception ex)
            {
                failed++;
                var real = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
                Console.WriteLine($"  [失败] {name}");
                Console.WriteLine($"         {real.GetType().Name}: {real.Message}");
            }
        }
    }
}

Console.WriteLine(new string('-', 72));
Console.WriteLine($"合计 {total} 个用例，通过 {total - failed}，失败 {failed}");
return failed == 0 ? 0 : 1;

static IEnumerable<object?[]> BuildArgumentRows(MethodInfo method)
{
    if (method.GetCustomAttribute<TheoryAttribute>() is null)
    {
        yield return Array.Empty<object?>();
        yield break;
    }

    foreach (var attribute in method.GetCustomAttributes<InlineDataAttribute>())
    {
        foreach (var row in attribute.GetData(method))
        {
            yield return row;
        }
    }
}

// ==================== 联网冒烟测试 ====================

/// <summary>依次用各在线平台跑一遍真实回测，验证接口可用性与数据连续性。</summary>
static async Task<int> RunLiveSmokeAsync()
{
    Console.WriteLine("联网冒烟测试：510500 · 近 1 年 · MA20 · 买入 -4% / 卖出 +5%");
    Console.WriteLine(new string('-', 78));

    var service = new BacktestService();
    var failed = 0;

    foreach (var provider in DataProviderRegistry.OnlineChoices)
    {
        var request = new BacktestRequest
        {
            Symbol = "510500",
            BenchmarkCode = "000300",
            Start = DateTime.Today.AddYears(-1),
            End = DateTime.Today,
            MaPeriod = 20,
            BuyDeviation = -4,
            SellDeviation = 5,
            InitialCapital = 100000,
        };

        try
        {
            var outcome = await service
                .RunAsync(request, DataSourceMode.Online, provider.Id)
                .ConfigureAwait(false);

            if (!outcome.Ok)
            {
                failed++;
                Console.WriteLine($"[失败] {provider.Name,-8} {outcome.Result.Error}");
                continue;
            }

            var result = outcome.Result;
            Console.WriteLine(
                $"[通过] {provider.Name,-8} 来源={outcome.SourceName,-6} 名称={result.Stock.Name,-12} " +
                $"{result.FirstDate:yyyy-MM-dd}~{result.LastDate:yyyy-MM-dd} " +
                $"交易日={result.Deviations.Count,4} 交易={result.Trades.Count,2} " +
                $"策略={result.Metrics.StrategyReturn * 100,7:F2}% 基准={result.Metrics.BenchmarkReturn * 100,7:F2}%");
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine($"[失败] {provider.Name,-8} {ex.GetType().Name}: {ex.Message}");
        }
    }

    Console.WriteLine(new string('-', 78));

    // 实时行情链路（日间监测 / 大屏 / 浮窗都依赖它）
    Console.WriteLine("实时行情（日间监测数据链路）：");
    try
    {
        var realtime = new RealtimeQuoteService();
        var symbols = new[]
        {
            SymbolParser.Parse("510500"),
            SymbolParser.Parse("600519"),
            SymbolParser.Parse("300750"),
        };

        var batch = await realtime.FetchAsync(symbols).ConfigureAwait(false);
        if (!batch.HasQuotes)
        {
            failed++;
            Console.WriteLine($"[失败] 实时行情 {batch.Message}");
        }
        else
        {
            Console.WriteLine($"[通过] 来源={batch.SourceName} 时间={batch.FetchedAt:HH:mm:ss} 条数={batch.Quotes.Count} 耗时={batch.LatencyMs}ms");
            foreach (var quote in batch.Quotes.Values)
            {
                Console.WriteLine(
                    $"       {quote.Symbol,-10} {quote.Name,-14} 现价={quote.Price,9:F3} " +
                    $"昨收={quote.PrevClose,9:F3} 涨跌={quote.ChangeRate * 100,6:F2}% 量={quote.Volume,10:F0}");
            }
        }
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[失败] 实时行情 {ex.GetType().Name}: {ex.Message}");
    }

    Console.WriteLine(new string('-', 78));
    Console.WriteLine(failed == 0 ? "全部在线平台可用。" : $"有 {failed} 个平台不可用。");
    return failed == 0 ? 0 : 1;
}
        // —— AI 连通性（仅在设置 JASEQ_AI_TEST_KEY 时执行，避免把 Key 写进代码）——
        var aiKey = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_KEY");
        if (!string.IsNullOrWhiteSpace(aiKey))
        {
            var aiBase = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_BASE") ?? "https://opencode.ai/zen/go/v1";
            var aiModel = Environment.GetEnvironmentVariable("JASEQ_AI_TEST_MODEL") ?? "deepseek-v4.1-flash";
            var provider = new StockLab.Core.Models.AiProviderSetting
            {
                Id = "opencode",
                Name = "OpenCode Go",
                BaseUrl = aiBase,
                Model = aiModel,
                ApiKey = aiKey,
                AuthMode = "bearer",
            };

            Console.WriteLine();
            Console.WriteLine("AI 连通性（真实调用）：");
            var client = new StockLab.Core.Services.AiChatService();
            var result = client.TestAsync(provider).GetAwaiter().GetResult();
            if (result.Ok)
            {
                Console.WriteLine($"[通过] {aiModel} @ {aiBase} · {result.LatencyMs}ms · 返回：{result.Text.Trim()}");
            }
            else
            {
                Console.WriteLine($"[失败] {aiModel} @ {aiBase} → {result.Error}");
            }
        }
