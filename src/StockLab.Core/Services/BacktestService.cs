// ********************************************
//  ClassName：       BacktestService.cs
//  CreateTime：      2026-11-30  16:52
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  19:50
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Data;
using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>回测执行结果（含数据源信息与提示）。</summary>
public sealed class BacktestOutcome
{
    public BacktestResult Result { get; init; } = new();

    /// <summary>实际使用的行情来源显示名。</summary>
    public string SourceName { get; init; } = string.Empty;

    /// <summary>实际使用的平台标识，如 tencent / ths。</summary>
    public string ProviderId { get; init; } = string.Empty;

    /// <summary>是否使用了离线演示数据。</summary>
    public bool IsDemo { get; init; }

    /// <summary>数据源切换、降级等提示信息。</summary>
    public IReadOnlyList<string> Messages { get; init; } = Array.Empty<string>();

    public bool Ok => !Result.HasError;

    public static BacktestOutcome Fail(BacktestRequest request, string message) => new()
    {
        Result = BacktestResult.Failed(request, message),
    };
}

/// <summary>
/// 回测服务：解析代码 → 按指定/自动数据平台拉取标的与基准行情（含均线预热区间）→ 交给回测引擎。
/// </summary>
public class BacktestService
{
    private readonly MarketDataService _market;

    public BacktestService(MarketDataService? market = null)
    {
        _market = market ?? new MarketDataService();
    }

    /// <summary>当前可用数据平台。</summary>
    public IReadOnlyList<DataProviderInfo> Providers => _market.Providers;

    /// <summary>
    /// 执行回测。
    /// </summary>
    /// <param name="request">回测参数。</param>
    /// <param name="mode">数据源偏好：自动 / 仅在线 / 离线。</param>
    /// <param name="providerId">指定数据平台标识（为空则按注册表优先级自动尝试）。</param>
    /// <param name="customStock">用户导入的本地行情；非空时优先使用。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<BacktestOutcome> RunAsync(
        BacktestRequest request,
        DataSourceMode mode = DataSourceMode.Auto,
        string? providerId = null,
        BarSeries? customStock = null,
        CancellationToken cancellationToken = default)
    {
        request.Normalize();
        var messages = new List<string>();

        if (!SymbolParser.TryParse(request.Symbol, out var symbol, out var parseError))
        {
            return BacktestOutcome.Fail(request, parseError);
        }

        var index = IndexCatalog.Get(request.BenchmarkCode);

        // 均线预热：多取一段历史，保证起点当天就有均线值
        var warmupDays = Math.Clamp(request.MaPeriod * 3, 90, 800);
        var fetchFrom = request.Start.AddDays(-warmupDays);

        MarketLoadResult stockLoad;
        try
        {
            stockLoad = customStock is null || customStock.IsEmpty
                ? await _market.LoadAsync(symbol, fetchFrom, request.End, mode, providerId, cancellationToken).ConfigureAwait(false)
                : new MarketLoadResult
                {
                    Series = customStock,
                    SourceName = customStock.SourceName,
                    IsDemo = customStock.IsDemo,
                };
        }
        catch (Exception ex)
        {
            return BacktestOutcome.Fail(request, $"行情获取失败：{ex.Message}");
        }

        if (stockLoad.FallbackReason is not null)
        {
            messages.Add(stockLoad.FallbackReason);
        }

        BarSeries? benchmark = null;
        try
        {
            var indexSymbol = SymbolParser.FromIndex(index);
            var benchLoad = await _market
                .LoadAsync(indexSymbol, fetchFrom, request.End, mode, providerId, cancellationToken)
                .ConfigureAwait(false);
            benchmark = benchLoad.Series;
        }
        catch (Exception ex)
        {
            messages.Add($"基准指数（{index.Name}）加载失败：{ex.Message}，基准收益按 0 计。");
        }

        var result = Core.Backtest.DeviationBacktester.Run(stockLoad.Series, benchmark, request);
        if (result.HasError)
        {
            return new BacktestOutcome
            {
                Result = result,
                SourceName = stockLoad.SourceName,
                IsDemo = stockLoad.IsDemo,
                Messages = messages,
            };
        }

        if (result.Warnings.Count > 0)
        {
            messages.AddRange(result.Warnings);
        }

        return new BacktestOutcome
        {
            Result = result,
            SourceName = stockLoad.SourceName,
            ProviderId = providerId ?? string.Empty,
            IsDemo = stockLoad.IsDemo,
            Messages = messages,
        };
    }
}
