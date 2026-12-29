// ********************************************
//  ClassName：       RealtimeQuoteService.cs
//  CreateTime：      2026-11-30  21:05
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  10:30
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Collections.Concurrent;
using System.Diagnostics;
using StockLab.Core.Data;
using StockLab.Core.Data.Realtime;
using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 实时行情服务：**并发竞速**——所有数据源同时请求，谁先回来用谁，不再串行等待失败源。
/// 盘中按调用方给的 maxAge 决定是否复用缓存（盯盘时传 0，永远拉最新）。
/// </summary>
public sealed class RealtimeQuoteService
{
    /// <summary>默认缓存有效期。</summary>
    private static readonly TimeSpan DefaultMaxAge = TimeSpan.FromSeconds(1);

    /// <summary>接口全部失败时，最多用这么旧的缓存兜底。</summary>
    private static readonly TimeSpan CacheMaxAge = TimeSpan.FromMinutes(3);

    private readonly List<IRealtimeQuoteSource> _sources;

    // 刷新、详情、自选等可能并发抓取；普通 Dictionary 并发写会抛异常/损坏。
    private readonly ConcurrentDictionary<string, (RealtimeQuote Quote, DateTime At)> _cache = new(StringComparer.OrdinalIgnoreCase);

    public RealtimeQuoteService(IEnumerable<IRealtimeQuoteSource>? sources = null)
    {
        _sources = sources?.ToList()
                   ?? new List<IRealtimeQuoteSource>
                   {
                       new EastmoneyRealtimeSource(),
                       new TencentRealtimeSource(),
                   };
    }

    private readonly List<string> _priority = new();

    /// <summary>设置数据源优先级（id 列表，靠前的先用；未列出的排在后面）。</summary>
    public void SetPriority(IEnumerable<string>? ids)
    {
        _priority.Clear();
        if (ids is null)
        {
            return;
        }

        foreach (var id in ids)
        {
            if (!string.IsNullOrWhiteSpace(id) && !_priority.Contains(id))
            {
                _priority.Add(id);
            }
        }
    }

    /// <summary>当前排序后的数据源：优先级靠前的先发请求，其余作为备用同时竞速。</summary>
    private List<IRealtimeQuoteSource> OrderedSources()
    {
        if (_priority.Count == 0)
        {
            return _sources;
        }

        var ordered = _sources
            .OrderBy(s => _priority.IndexOf(s.Id) is var i && i >= 0 ? i : int.MaxValue)
            .ToList();
        return ordered;
    }

    /// <summary>最近一次成功命中的数据平台名称。</summary>
    public string LastSourceName { get; private set; } = string.Empty;

    /// <summary>最近一次抓取时间。</summary>
    public DateTime LastFetchedAt { get; private set; }

    /// <summary>最近一次抓取耗时（毫秒）。</summary>
    public long LastLatencyMs { get; private set; }

    /// <summary>批量抓取实时报价。</summary>
    /// <param name="symbols">需要报价的标的。</param>
    /// <param name="maxAge">缓存可接受的最大年龄；传 <see cref="TimeSpan.Zero"/> 表示强制拉取。</param>
    /// <param name="cancellationToken">取消标记。</param>
    public async Task<RealtimeQuoteBatch> FetchAsync(
        IReadOnlyList<SymbolInfo> symbols,
        TimeSpan? maxAge = null,
        CancellationToken cancellationToken = default)
    {
        if (symbols.Count == 0)
        {
            return new RealtimeQuoteBatch { Message = "没有需要监测的标的" };
        }

        var now = DateTime.Now;
        var ttl = maxAge ?? DefaultMaxAge;
        var fresh = new Dictionary<string, RealtimeQuote>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<SymbolInfo>();

        foreach (var symbol in symbols)
        {
            if (ttl > TimeSpan.Zero
                && _cache.TryGetValue(symbol.TencentId, out var cached)
                && now - cached.At <= ttl)
            {
                fresh[symbol.TencentId] = cached.Quote;
            }
            else
            {
                missing.Add(symbol);
            }
        }

        if (missing.Count == 0)
        {
            return new RealtimeQuoteBatch
            {
                Quotes = fresh,
                SourceName = LastSourceName,
                FetchedAt = LastFetchedAt == default ? now : LastFetchedAt,
            };
        }

        var errors = new List<string>();

        // 所有源同时发出请求，按返回先后取第一个有效结果
        // 胜出后立即取消其余仍挂着的请求，避免 600ms 轮询不断累积慢源的 10 秒请求。
        using var race = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = new List<Task<(IRealtimeQuoteSource Source, RealtimeQuoteFetch? Fetch, string? Error, long Ms)>>();
        foreach (var source in OrderedSources())
        {
            pending.Add(RunAsync(source, missing, race.Token));
        }

        while (pending.Count > 0)
        {
            var finished = await Task.WhenAny(pending).ConfigureAwait(false);
            pending.Remove(finished);

            var result = await finished.ConfigureAwait(false);
            if (result.Fetch is { Quotes.Count: > 0 } fetch)
            {
                foreach (var pair in fetch.Quotes)
                {
                    fresh[pair.Key] = pair.Value;
                    _cache[pair.Key] = (pair.Value, now);
                }

                LastSourceName = result.Source.Name;
                LastFetchedAt = now;
                LastLatencyMs = result.Ms;

                race.Cancel();

                return new RealtimeQuoteBatch
                {
                    Quotes = fresh,
                    SourceName = result.Source.Name,
                    FetchedAt = now,
                    LatencyMs = result.Ms,
                    Message = fresh.Count < symbols.Count ? $"部分标的无报价（{symbols.Count - fresh.Count} 只）" : null,
                };
            }

            if (result.Error is not null)
            {
                errors.Add($"{result.Source.Name}：{result.Error}");
            }
        }

        // 全部失败：用尚未过期的缓存兜底
        foreach (var pair in _cache.Where(c => now - c.Value.At <= CacheMaxAge))
        {
            fresh.TryAdd(pair.Key, pair.Value.Quote);
        }

        return new RealtimeQuoteBatch
        {
            Quotes = fresh,
            SourceName = fresh.Count > 0 ? "缓存" : string.Empty,
            FetchedAt = now,
            Message = string.Join(" · ", errors),
        };
    }

    private static async Task<(IRealtimeQuoteSource Source, RealtimeQuoteFetch? Fetch, string? Error, long Ms)> RunAsync(
        IRealtimeQuoteSource source,
        IReadOnlyList<SymbolInfo> symbols,
        CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var fetch = await source.FetchAsync(symbols, cancellationToken).ConfigureAwait(false);
            return (source, fetch, fetch.Quotes.Count == 0 ? fetch.Error ?? "无数据" : null, watch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            return (source, null, "已取消", watch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return (source, null, ex.Message, watch.ElapsedMilliseconds);
        }
    }
}
