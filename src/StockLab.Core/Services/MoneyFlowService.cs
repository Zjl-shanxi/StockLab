// ********************************************
//  ClassName：       MoneyFlowService.cs
//  CreateTime：      2026-11-30  23:40
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  04:10
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Data;
using StockLab.Core.Data.Realtime;
using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 资金流向服务：按标的缓存当日结果，避免反复点持仓行时重复请求。
/// </summary>
public sealed class MoneyFlowService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    private readonly EastmoneyMoneyFlowSource _source = new();

    private readonly Dictionary<string, (MoneyFlowSeries? Series, DateTime At)> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>拉取资金流向（失败返回 null，界面显示「暂无数据」）。</summary>
    public async Task<MoneyFlowSeries?> GetAsync(SymbolInfo symbol, int days = 120, CancellationToken cancellationToken = default)
    {
        var now = DateTime.Now;
        if (_cache.TryGetValue(symbol.TencentId, out var cached) && now - cached.At <= CacheTtl)
        {
            return cached.Series;
        }

        MoneyFlowSeries? series = null;
        try
        {
            series = await _source.FetchAsync(symbol, days, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            series = null;
        }

        _cache[symbol.TencentId] = (series, now);
        return series;
    }
}
