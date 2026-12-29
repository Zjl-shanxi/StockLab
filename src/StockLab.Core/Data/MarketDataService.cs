// ********************************************
//  ClassName：       MarketDataService.cs
//  CreateTime：      2026-11-30  16:48
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  19:46
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>
/// 行情服务：按平台注册表的优先级依次尝试在线数据源，
/// 指定平台时只走该平台；全部失败后按模式决定是否回退离线演示数据。
/// 结果按「标的 + 区间 + 平台」缓存到内存，避免重复联网。
/// </summary>
public class MarketDataService
{
    private readonly IReadOnlyList<DataProviderInfo> _providers;
    private readonly Dictionary<string, MarketLoadResult> _cache = new();
    private readonly object _gate = new();

    public MarketDataService(IEnumerable<DataProviderInfo>? providers = null, Storage.BarCache? barCache = null)
    {
        _providers = providers?.ToArray() ?? DataProviderRegistry.All;
        Cache = barCache;
    }

    /// <summary>本地日线缓存（可在设置目录确定后补挂）。</summary>
    public Storage.BarCache? Cache { get; set; }

    /// <summary>当前可用的数据平台（含离线源）。</summary>
    public IReadOnlyList<DataProviderInfo> Providers => _providers;

    /// <summary>
    /// 加载日线。
    /// </summary>
    /// <param name="symbol">标准化标的。</param>
    /// <param name="from">起始日期（含）。</param>
    /// <param name="to">截止日期（含）。</param>
    /// <param name="mode">数据源偏好。</param>
    /// <param name="providerId">指定平台标识；为空表示按优先级自动尝试。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="InvalidOperationException">严格在线模式下所有平台均失败。</exception>
    public async Task<MarketLoadResult> LoadAsync(
        SymbolInfo symbol,
        DateTime from,
        DateTime to,
        DataSourceMode mode,
        string? providerId = null,
        CancellationToken cancellationToken = default)
    {
        from = from.Date;
        to = to.Date;

        var key = $"{symbol.TencentId}|{from:yyyyMMdd}|{to:yyyyMMdd}|{(int)mode}|{providerId}";

        lock (_gate)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        MarketLoadResult result;
        try
        {
            result = await LoadCoreAsync(symbol, from, to, mode, providerId, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (mode != DataSourceMode.Offline && Cache is { Enabled: true })
        {
            // 联网失败 → 用本地缓存兜底，界面仍能出图
            var cached = Cache!.Load(symbol.TencentId);
            if (cached.Count < 2)
            {
                throw;
            }

            var cachedSeries = new BarSeries
            {
                Symbol = symbol.TencentId,
                Name = symbol.Code,
                Bars = cached,
            };

            result = new MarketLoadResult
            {
                Series = cachedSeries,
                SourceName = "本地缓存",
                IsDemo = false,
                FallbackReason = $"联网失败，已用本地缓存（截至 {cached[^1].Date:yyyy-MM-dd}）：{ex.Message}",
            };
        }

        // 成功拿到在线数据 → 落库（幂等）；离线演示数据不写
        if (Cache is { Enabled: true } && !result.IsDemo && result.Series.Bars.Count > 1)
        {
            Cache.Save(symbol.TencentId, result.Series.Bars);
        }

        lock (_gate)
        {
            _cache[key] = result;
        }

        return result;
    }

    /// <summary>清空缓存，配合「重新拉取」使用。</summary>
    public void ClearCache()
    {
        lock (_gate)
        {
            _cache.Clear();
        }
    }

    private async Task<MarketLoadResult> LoadCoreAsync(
        SymbolInfo symbol,
        DateTime from,
        DateTime to,
        DataSourceMode mode,
        string? providerId,
        CancellationToken cancellationToken)
    {
        if (mode == DataSourceMode.Offline)
        {
            return await LoadOfflineAsync(symbol, from, to, null, cancellationToken).ConfigureAwait(false);
        }

        if (!string.IsNullOrWhiteSpace(providerId))
        {
            var provider = DataProviderRegistry.Find(providerId)
                           ?? _providers.FirstOrDefault(x => x.Id == providerId)
                           ?? throw new InvalidOperationException($"未找到数据平台「{providerId}」。");

            if (provider.Kind == DataProviderKind.Offline)
            {
                return await LoadOfflineAsync(symbol, from, to, null, cancellationToken).ConfigureAwait(false);
            }

            try
            {
                var series = await provider.Source.GetDailyBarsAsync(symbol, from, to, cancellationToken).ConfigureAwait(false);
                if (series.IsEmpty)
                {
                    throw new InvalidOperationException($"{provider.Name}：返回空数据");
                }

                return new MarketLoadResult
                {
                    Series = series,
                    SourceName = provider.Name,
                    IsDemo = false,
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (mode == DataSourceMode.Auto)
            {
                return await LoadOfflineAsync(symbol, from, to, $"{provider.Name}：{Trim(ex.Message)}", cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"{provider.Name} 行情获取失败：{ex.Message}", ex);
            }
        }

        // 未指定平台：按注册表顺序尝试
        var errors = new List<string>();

        foreach (var provider in _providers.Where(x => x.Kind == DataProviderKind.Online && x.InAutoChain))
        {
            try
            {
                var series = await provider.Source.GetDailyBarsAsync(symbol, from, to, cancellationToken).ConfigureAwait(false);
                if (series.IsEmpty)
                {
                    errors.Add($"{provider.Name}：返回空数据");
                    continue;
                }

                return new MarketLoadResult
                {
                    Series = series,
                    SourceName = provider.Name,
                    IsDemo = false,
                    FallbackReason = errors.Count > 0 ? $"{errors[0]}，已切换 {provider.Name}。" : null,
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors.Add($"{provider.Name}：{Trim(ex.Message)}");
            }
        }

        if (mode == DataSourceMode.Online)
        {
            throw new InvalidOperationException("在线行情获取失败：" + string.Join("；", errors));
        }

        return await LoadOfflineAsync(symbol, from, to, "在线行情不可用（" + string.Join("；", errors) + "）", cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<MarketLoadResult> LoadOfflineAsync(
        SymbolInfo symbol,
        DateTime from,
        DateTime to,
        string? reason,
        CancellationToken cancellationToken)
    {
        var offline = _providers.FirstOrDefault(x => x.Kind == DataProviderKind.Offline)
                      ?? DataProviderRegistry.Offline;

        var series = await offline.Source.GetDailyBarsAsync(symbol, from, to, cancellationToken).ConfigureAwait(false);

        return new MarketLoadResult
        {
            Series = series,
            SourceName = offline.Name,
            IsDemo = true,
            FallbackReason = reason is null ? null : reason + "，已切换为离线演示数据。",
        };
    }

    private static string Trim(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "未知错误";
        }

        var text = message.Replace("\r", " ").Replace("\n", " ").Trim();
        return text.Length > 80 ? text[..80] + "…" : text;
    }
}
