using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using StockLab.Core.Models;

namespace StockLab.Core.Data.Sectors;

/// <summary>
/// 东方财富板块分析数据源：概念 + 行业板块列表 → 初筛重点板块 → 并发拉取 3 个月日线计算趋势与强度。
/// 列表接口（push2）与历史接口（push2his）使用多个主机/重试，规避单点限流或域名解析到异常节点。
/// </summary>
public sealed class SectorAnalysisService
{
    private const string BoardFields = "f2,f3,f6,f8,f12,f14,f20,f24,f25,f62,f104,f105,f106,f128,f136,f140,f141";

    private const string LeaderFields = "f2,f3,f6,f8,f12,f14,f20,f24,f25,f62";

    // 东方财富 clist 单页实际上限 100；超过会被静默截断，因此按 100 分页拉全量。
    private const int BoardPageSize = 100;

    private const int MaxBoardPages = 12;

    private const int HistoryConcurrency = 5;

    // 东财“昨日连板 / 涨停统计 / ST股 / 融资融券”等交易型或成分集合不是行业主题，剔除以免极端值污染主线判断。
    private static readonly string[] ExcludedNameFragments =
    {
        "昨日", "连板", "打板", "涨停", "跌停", "ST股", "摘帽", "高送转", "次新股", "百元股", "低价股", "微盘股",
        "破净股", "融资融券", "转融券", "沪股通", "深股通", "富时罗素", "MSCI", "标普", "标准普尔",
        "机构重仓", "基金重仓", "QFII", "社保重仓", "养老金", "北向资金", "证金持股", "预盈预增", "预亏预减",
    };

    private static readonly string[] ListHosts =
    {
        // 2026-12-31 实测：push2 会解析到失效节点（47.112.165.11 等），push2test CDN 稳定可用。
        "https://push2test.eastmoney.com",
        "https://push2.eastmoney.com",
        "https://1.push2.eastmoney.com",
        "https://2.push2.eastmoney.com",
        "https://82.push2.eastmoney.com",
        "https://7.push2.eastmoney.com",
    };

    // push2test 同时提供板块日线；push2his 保留为备用。
    private static readonly string[] HistoryHosts =
    {
        "https://push2test.eastmoney.com",
        "https://push2his.eastmoney.com",
    };

    // 用户关注度高的主题，优先纳入重点分析（仍会做完整 3 个月计算，不影响其它板块搜索查看）。
    private static readonly string[] SeedKeywords =
    {
        "量子", "创新药", "CPO", "PCB", "光模块", "算力",
    };

    private readonly HttpClient _http;

    private IReadOnlyList<SectorDailyBar> _benchmarkBars = Array.Empty<SectorDailyBar>();

    private DateTime _benchmarkLoadedAt = DateTime.MinValue;

    public SectorAnalysisService(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(8),
                DefaultRequestVersion = HttpVersion.Version11,
                DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
            };
        }

        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");
    }

    /// <summary>板块分析主数据：概念 576 / 行业 495 个板块的完整列表 + 重点板块的 3 个月强度。</summary>
    public async Task<SectorAnalysisSnapshot> FetchAsync(
        IProgress<SectorAnalysisProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report(new SectorAnalysisProgress("正在获取概念与行业板块列表…", 0, 1));
        var conceptTask = FetchAllBoardsAsync("m:90+t:3", concept: true, cancellationToken);
        var industryTask = FetchAllBoardsAsync("m:90+t:2", concept: false, cancellationToken);
        var benchmarkTask = GetBenchmarkBarsAsync(cancellationToken);
        await Task.WhenAll(conceptTask, industryTask, benchmarkTask).ConfigureAwait(false);

        var conceptResult = await conceptTask.ConfigureAwait(false);
        var industryResult = await industryTask.ConfigureAwait(false);
        var concepts = conceptResult.Boards;
        var industries = industryResult.Boards;
        var benchmark = await benchmarkTask.ConfigureAwait(false);
        if (concepts.Count == 0 && industries.Count == 0)
        {
            throw new InvalidOperationException("板块列表获取失败：东方财富接口暂时不可用，请稍后重试。");
        }

        var all = concepts.Concat(industries).ToList();
        foreach (var board in all) board.QuickScore = SectorAnalysisCalculator.QuickScore(board);

        var focus = PickFocus(concepts, quickCount: 12, amountCount: 3, dayCount: 2)
            .Concat(PickFocus(industries, quickCount: 8, amountCount: 2, dayCount: 1))
            .DistinctBy(b => b.Code)
            .ToList();

        progress?.Report(new SectorAnalysisProgress("正在计算重点板块近 3 个月走势…", 0, Math.Max(1, focus.Count)));
        var results = new ConcurrentBag<SectorBoardAnalysis>();
        var completed = 0;
        var failed = 0;
        await Parallel.ForEachAsync(
            focus,
            new ParallelOptions { MaxDegreeOfParallelism = HistoryConcurrency, CancellationToken = cancellationToken },
            async (board, token) =>
            {
                var bars = await FetchBoardBarsAsync(board.Code, token).ConfigureAwait(false);
                if (bars.Count >= 5)
                {
                    var metrics = SectorAnalysisCalculator.Compute(board, bars, benchmark);
                    results.Add(new SectorBoardAnalysis { Board = board, Metrics = metrics });
                }
                else
                {
                    Interlocked.Increment(ref failed);
                }

                var done = Interlocked.Increment(ref completed);
                progress?.Report(new SectorAnalysisProgress("正在计算重点板块近 3 个月走势…", done, Math.Max(1, focus.Count)));
            }).ConfigureAwait(false);

        progress?.Report(new SectorAnalysisProgress("板块强度计算完成", Math.Max(1, focus.Count), Math.Max(1, focus.Count)));
        return new SectorAnalysisSnapshot
        {
            FetchedAt = DateTime.Now,
            AllBoards = all,
            FocusBoards = results.OrderByDescending(r => r.TotalScore).ThenByDescending(r => r.Board.Change60d).ToList(),
            ConceptCount = concepts.Count,
            IndustryCount = industries.Count,
            FailedHistoryCount = failed,
            BenchmarkReturn20d = SectorAnalysisCalculator.PeriodReturn(benchmark, 1),
            BenchmarkReturn60d = SectorAnalysisCalculator.PeriodReturn(benchmark, 3),
            UniverseComplete = conceptResult.RawCount > 0 && industryResult.RawCount > 0
                && (conceptResult.Total <= 0 || conceptResult.RawCount >= conceptResult.Total)
                && (industryResult.Total <= 0 || industryResult.RawCount >= industryResult.Total),
        };
    }

    /// <summary>加载单个板块详情：3 个月日线（可复用已计算指标）+ 按近 60 日涨幅排序的领涨龙头。</summary>
    public async Task<SectorBoardDetail?> LoadDetailAsync(
        SectorBoardInfo board,
        SectorAnalysisMetrics? cachedMetrics = null,
        CancellationToken cancellationToken = default)
    {
        var benchmarkTask = cachedMetrics is null ? GetBenchmarkBarsAsync(cancellationToken) : Task.FromResult(_benchmarkBars);
        var barsTask = cachedMetrics is null ? FetchBoardBarsAsync(board.Code, cancellationToken) : Task.FromResult<IReadOnlyList<SectorDailyBar>>(Array.Empty<SectorDailyBar>());
        var leadersTask = FetchLeadersAsync(board.Code, cancellationToken);
        await Task.WhenAll(benchmarkTask, barsTask, leadersTask).ConfigureAwait(false);

        var metrics = cachedMetrics;
        if (metrics is null)
        {
            var bars = await barsTask.ConfigureAwait(false);
            if (bars.Count < 5)
            {
                return null;
            }

            metrics = SectorAnalysisCalculator.Compute(board, bars, await benchmarkTask.ConfigureAwait(false));
        }

        metrics.Leaders = await leadersTask.ConfigureAwait(false);
        return new SectorBoardDetail { Board = board, Metrics = metrics };
    }

    private static List<SectorBoardInfo> PickFocus(
        IReadOnlyList<SectorBoardInfo> boards,
        int quickCount,
        int amountCount,
        int dayCount)
    {
        var selected = new List<SectorBoardInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(IEnumerable<SectorBoardInfo> source, int count)
        {
            foreach (var board in source.Take(count))
            {
                if (seen.Add(board.Code)) selected.Add(board);
            }
        }

        Add(boards.OrderByDescending(b => b.QuickScore), quickCount);
        Add(boards.OrderByDescending(b => b.Amount), amountCount);
        Add(boards.OrderByDescending(b => b.ChangePercent), dayCount);
        Add(boards.Where(b => SeedKeywords.Any(k => b.Name.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(b => b.QuickScore), 6);
        return selected;
    }

    private async Task<(List<SectorBoardInfo> Boards, int RawCount, int Total)> FetchAllBoardsAsync(string market, bool concept, CancellationToken cancellationToken)
    {
        var boards = new List<SectorBoardInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rawSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var total = 0;
        for (var page = 1; page <= MaxBoardPages; page++)
        {
            var path = $"/api/qt/clist/get?pn={page}&pz={BoardPageSize}&po=1&np=1&fltt=2&invt=2&fid=f3&fs={market}&fields={BoardFields}";
            var json = await GetJsonAsync(path, historyHost: false, cancellationToken).ConfigureAwait(false);
            if (json is null) break;
            var (items, pageTotal) = ParseBoardList(json, concept);
            if (pageTotal > 0) total = pageTotal;
            foreach (var item in items)
            {
                rawSeen.Add(item.Code);
                if (IsThematicBoard(item.Name) && seen.Add(item.Code)) boards.Add(item);
            }

            if (items.Count == 0) break;
            if (total > 0 && rawSeen.Count >= total) break;
            if (total <= 0 && items.Count < BoardPageSize) break;
        }

        return (boards, rawSeen.Count, total);
    }

    private static bool IsThematicBoard(string name) =>
        !ExcludedNameFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private async Task<IReadOnlyList<SectorDailyBar>> FetchBoardBarsAsync(string boardCode, CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync(KlinePath("90." + boardCode), historyHost: true, cancellationToken).ConfigureAwait(false);
        return json is null ? Array.Empty<SectorDailyBar>() : ParseBars(json);
    }

    private async Task<IReadOnlyList<SectorLeaderStock>> FetchLeadersAsync(string boardCode, CancellationToken cancellationToken)
    {
        // 测试节点不提供个股 f24（60 日涨幅），因此按今日涨幅取领涨龙头；界面不再把 f24=0 误当成 3 月涨幅。
        var path = $"/api/qt/clist/get?pn=1&pz=8&po=1&np=1&fltt=2&invt=2&fid=f3&fs=b:{boardCode}+f:!50&fields={LeaderFields}";
        var json = await GetJsonAsync(path, historyHost: false, cancellationToken).ConfigureAwait(false);
        return json is null ? Array.Empty<SectorLeaderStock>() : ParseLeaders(json);
    }

    private async Task<IReadOnlyList<SectorDailyBar>> GetBenchmarkBarsAsync(CancellationToken cancellationToken)
    {
        if (_benchmarkBars.Count > 0 && DateTime.Now - _benchmarkLoadedAt < TimeSpan.FromMinutes(10))
        {
            return _benchmarkBars;
        }

        var json = await GetJsonAsync(KlinePath("1.000300"), historyHost: true, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<SectorDailyBar> bars = json is null ? Array.Empty<SectorDailyBar>() : ParseBars(json);
        if (bars.Count > 0)
        {
            _benchmarkBars = bars;
            _benchmarkLoadedAt = DateTime.Now;
        }

        return _benchmarkBars;
    }

    private static string KlinePath(string secid) =>
        $"/api/qt/stock/kline/get?secid={secid}&klt=101&fqt=1&lmt=100&end=20500101&fields1=f1,f2,f3,f4,f5,f6&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61";

    private async Task<string?> GetJsonAsync(string pathAndQuery, bool historyHost, CancellationToken cancellationToken)
    {
        var hosts = historyHost ? HistoryHosts : ListHosts;
        var rounds = historyHost ? 6 : 3;
        for (var round = 0; round < rounds; round++)
        {
            foreach (var host in hosts)
            {
                try
                {
                    using var response = await _http.GetAsync(host + pathAndQuery, cancellationToken).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode) continue;
                    var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    if (!text.Contains("\"rc\":0", StringComparison.Ordinal)) continue;
                    // 部分备用主机对板块 K 线返回空数组（rc=0 但没有数据），不能当成成功结果直接结束。
                    if (historyHost && text.Contains("\"klines\":[]", StringComparison.Ordinal)) continue;
                    return text;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    // 单节点失败 / 限流 / 解析异常：尝试下一个主机。
                }
            }

            if (round + 1 < rounds)
            {
                await Task.Delay(180, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    /// <summary>解析 clist/get 的板块列表（data.diff 数组或对象）。</summary>
    public static (List<SectorBoardInfo> Items, int Total) ParseBoardList(string json, bool concept)
    {
        var items = new List<SectorBoardInfo>();
        var total = 0;
        try
        {
            var root = JsonNode.Parse(json);
            var data = root?["data"];
            if (data is null) return (items, total);
            total = ToInt(data["total"]);
            foreach (var node in DiffItems(data))
            {
                if (node is null) continue;
                var code = node["f12"]?.GetValue<string>();
                var name = node["f14"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name)) continue;
                items.Add(new SectorBoardInfo
                {
                    Code = code!.Trim(),
                    Name = name!.Trim(),
                    IsConcept = concept,
                    Price = ToDouble(node["f2"]),
                    ChangePercent = ToDouble(node["f3"]),
                    Amount = ToDouble(node["f6"]),
                    TurnoverRate = ToDouble(node["f8"]),
                    MarketCap = ToDouble(node["f20"]),
                    Change60d = ToDouble(node["f24"]),
                    ChangeYtd = ToDouble(node["f25"]),
                    MainNetInflow = ToDouble(node["f62"]),
                    UpCount = ToInt(node["f104"]),
                    DownCount = ToInt(node["f105"]),
                    FlatCount = ToInt(node["f106"]),
                    LeaderName = node["f128"]?.GetValue<string>() ?? string.Empty,
                    LeaderChangePercent = ToDouble(node["f136"]),
                    LeaderCode = node["f140"]?.GetValue<string>() ?? string.Empty,
                });
            }
        }
        catch (JsonException)
        {
            return (items, total);
        }

        return (items, total);
    }

    /// <summary>解析日线 klines：日期,开,收,高,低,量,额,振幅,涨跌幅,涨跌额,换手率。</summary>
    public static List<SectorDailyBar> ParseBars(string json)
    {
        var bars = new List<SectorDailyBar>();
        try
        {
            var root = JsonNode.Parse(json);
            if (root?["data"]?["klines"] is not JsonArray klines) return bars;
            foreach (var node in klines)
            {
                var line = node?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = line.Split(',');
                if (parts.Length < 11) continue;
                if (!DateOnly.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
                bars.Add(new SectorDailyBar
                {
                    Date = date,
                    Open = ParseDouble(parts[1]),
                    Close = ParseDouble(parts[2]),
                    High = ParseDouble(parts[3]),
                    Low = ParseDouble(parts[4]),
                    Volume = ParseDouble(parts[5]),
                    Amount = ParseDouble(parts[6]),
                    ChangePercent = ParseDouble(parts[8]),
                    TurnoverRate = ParseDouble(parts[10]),
                });
            }
        }
        catch (JsonException)
        {
            return bars;
        }

        return bars;
    }

    /// <summary>解析板块成分股（按 f24 近 60 日涨幅排序取前几只）。</summary>
    public static List<SectorLeaderStock> ParseLeaders(string json)
    {
        var leaders = new List<SectorLeaderStock>();
        try
        {
            var root = JsonNode.Parse(json);
            var data = root?["data"];
            if (data is null) return leaders;
            foreach (var node in DiffItems(data))
            {
                if (node is null) continue;
                var code = node["f12"]?.GetValue<string>();
                var name = node["f14"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name)) continue;
                leaders.Add(new SectorLeaderStock
                {
                    Code = code!.Trim(),
                    Name = name!.Trim(),
                    Price = ToDouble(node["f2"]),
                    ChangePercent = ToDouble(node["f3"]),
                    Amount = ToDouble(node["f6"]),
                    TurnoverRate = ToDouble(node["f8"]),
                    MarketCap = ToDouble(node["f20"]),
                    Change60d = ToDouble(node["f24"]),
                    ChangeYtd = ToDouble(node["f25"]),
                    MainNetInflow = ToDouble(node["f62"]),
                });
            }
        }
        catch (JsonException)
        {
            return leaders;
        }

        return leaders;
    }

    private static IEnumerable<JsonNode?> DiffItems(JsonNode data)
    {
        var diff = data["diff"];
        if (diff is JsonArray array)
        {
            foreach (var item in array) yield return item;
            yield break;
        }

        if (diff is JsonObject map)
        {
            foreach (var pair in map) yield return pair.Value;
        }
    }

    private static double ToDouble(JsonNode? node)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<double>(out var number)) return double.IsFinite(number) ? number : 0d;
            if (value.TryGetValue<string>(out var text)) return ParseDouble(text);
        }

        return 0d;
    }

    private static int ToInt(JsonNode? node)
    {
        var value = ToDouble(node);
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }

    private static double ParseDouble(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : 0d;
}
