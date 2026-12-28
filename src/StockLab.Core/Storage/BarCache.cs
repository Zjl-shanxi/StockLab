// ********************************************
//  ClassName：       BarCache.cs
//  CreateTime：      2026-12-04  17:05
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  17:18
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Diagnostics;
using Microsoft.Data.Sqlite;
using StockLab.Core.Models;

namespace StockLab.Core.Storage;

/// <summary>缓存概况。</summary>
public sealed record BarCacheStats(int Symbols, int Bars, DateTime? Oldest, DateTime? Newest, long Bytes)
{
    /// <summary>一句话描述。</summary>
    public string Describe() => Symbols == 0
        ? "本地缓存为空"
        : $"{Symbols} 只 · {Bars} 根日线 · {(Oldest is { } o ? o.ToString("yyyy-MM-dd") : "—")} → "
          + $"{(Newest is { } n ? n.ToString("yyyy-MM-dd") : "—")} · {Bytes / 1024d / 1024d:0.0} MB";
}

/// <summary>
/// 日线本地缓存（SQLite）。表结构：
/// <c>bars(symbol, date, open, high, low, close, volume)</c>，主键 (symbol, date)，写入即覆盖（幂等）。
///
/// 用途：
/// - 启动先读库，不必每次联网拉全部历史；
/// - 弱网/接口抖动时用库里的数据继续渲染；
/// - 每天只补最新几根（增量 upsert）。
/// </summary>
public sealed class BarCache : IDisposable
{
    private readonly string? _databasePath;
    private readonly object _gate = new();
    private SqliteConnection? _connection;

    /// <summary>创建缓存。</summary>
    /// <param name="directory">存放目录；为空表示禁用缓存（不落盘，所有方法退化为空实现）。</param>
    public BarCache(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(directory);
            _databasePath = Path.Combine(directory, "bars.db");
            Open();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("初始化本地行情缓存失败", ex);
            _databasePath = null;
        }
    }

    /// <summary>是否可用。</summary>
    public bool Enabled => _databasePath is not null && _connection is not null;

    /// <summary>数据库文件路径。</summary>
    public string? DatabasePath => _databasePath;

    /// <summary>读取某标的的日线（按日期升序）。</summary>
    public IReadOnlyList<Bar> Load(string symbol, int maxCount = 800)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(symbol))
        {
            return Array.Empty<Bar>();
        }

        try
        {
            lock (_gate)
            {
                using var command = _connection!.CreateCommand();
                command.CommandText = @"
SELECT date, open, high, low, close, volume FROM (
    SELECT date, open, high, low, close, volume FROM bars WHERE symbol = $symbol ORDER BY date DESC LIMIT $limit
) ORDER BY date ASC;";
                command.Parameters.AddWithValue("$symbol", symbol);
                command.Parameters.AddWithValue("$limit", Math.Max(1, maxCount));

                var list = new List<Bar>(maxCount);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    list.Add(new Bar(
                        DateTime.Parse(reader.GetString(0)),
                        reader.GetDouble(1),
                        reader.GetDouble(2),
                        reader.GetDouble(3),
                        reader.GetDouble(4),
                        reader.GetDouble(5)));
                }

                return list;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"读取本地缓存失败：{symbol}", ex);
            return Array.Empty<Bar>();
        }
    }

    /// <summary>写入（或更新）某标的的日线，幂等。</summary>
    public int Save(string symbol, IEnumerable<Bar> bars)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(symbol) || bars is null)
        {
            return 0;
        }

        var rows = bars.Where(b => b.Close > 0).ToList();
        if (rows.Count == 0)
        {
            return 0;
        }

        try
        {
            lock (_gate)
            {
                using var transaction = _connection!.BeginTransaction();
                using var command = _connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = @"
INSERT INTO bars (symbol, date, open, high, low, close, volume)
VALUES ($symbol, $date, $open, $high, $low, $close, $volume)
ON CONFLICT(symbol, date) DO UPDATE SET
    open = excluded.open, high = excluded.high, low = excluded.low,
    close = excluded.close, volume = excluded.volume;";

                var symbolParam = command.Parameters.Add("$symbol", SqliteType.Text);
                var dateParam = command.Parameters.Add("$date", SqliteType.Text);
                var openParam = command.Parameters.Add("$open", SqliteType.Real);
                var highParam = command.Parameters.Add("$high", SqliteType.Real);
                var lowParam = command.Parameters.Add("$low", SqliteType.Real);
                var closeParam = command.Parameters.Add("$close", SqliteType.Real);
                var volumeParam = command.Parameters.Add("$volume", SqliteType.Real);

                symbolParam.Value = symbol;

                var written = 0;
                foreach (var bar in rows)
                {
                    dateParam.Value = bar.Date.Date.ToString("yyyy-MM-dd");
                    openParam.Value = bar.Open;
                    highParam.Value = bar.High;
                    lowParam.Value = bar.Low;
                    closeParam.Value = bar.Close;
                    volumeParam.Value = bar.Volume;
                    written += command.ExecuteNonQuery();
                }

                transaction.Commit();
                return written;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"写入本地缓存失败：{symbol}", ex);
            return 0;
        }
    }

    /// <summary>某标的已缓存到哪一天。</summary>
    public DateTime? LastDate(string symbol)
    {
        if (!Enabled)
        {
            return null;
        }

        try
        {
            lock (_gate)
            {
                using var command = _connection!.CreateCommand();
                command.CommandText = "SELECT MAX(date) FROM bars WHERE symbol = $symbol;";
                command.Parameters.AddWithValue("$symbol", symbol);
                var value = command.ExecuteScalar() as string;
                return value is null ? null : DateTime.Parse(value);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("读取缓存最新日期失败", ex);
            return null;
        }
    }

    /// <summary>缓存概况。</summary>
    public BarCacheStats GetStats()
    {
        if (!Enabled)
        {
            return new BarCacheStats(0, 0, null, null, 0);
        }

        try
        {
            lock (_gate)
            {
                using var command = _connection!.CreateCommand();
                command.CommandText = "SELECT COUNT(DISTINCT symbol), COUNT(*), MIN(date), MAX(date) FROM bars;";
                using var reader = command.ExecuteReader();
                if (!reader.Read())
                {
                    return new BarCacheStats(0, 0, null, null, 0);
                }

                var symbols = reader.GetInt32(0);
                var bars = reader.GetInt32(1);
                var oldest = reader.IsDBNull(2) ? (DateTime?)null : DateTime.Parse(reader.GetString(2));
                var newest = reader.IsDBNull(3) ? (DateTime?)null : DateTime.Parse(reader.GetString(3));
                var bytes = _databasePath is not null && File.Exists(_databasePath)
                    ? new FileInfo(_databasePath).Length
                    : 0;

                return new BarCacheStats(symbols, bars, oldest, newest, bytes);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("读取缓存概况失败", ex);
            return new BarCacheStats(0, 0, null, null, 0);
        }
    }

    /// <summary>清空缓存。</summary>
    public void Clear()
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                using var command = _connection!.CreateCommand();
                command.CommandText = "DELETE FROM bars;";
                command.ExecuteNonQuery();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("清空本地缓存失败", ex);
        }
    }

    private void Open()
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        }.ToString();

        _connection = new SqliteConnection(connectionString);
        _connection.Open();

        using var command = _connection.CreateCommand();
        command.CommandText = @"
CREATE TABLE IF NOT EXISTS bars (
    symbol TEXT NOT NULL,
    date   TEXT NOT NULL,
    open   REAL NOT NULL,
    high   REAL NOT NULL,
    low    REAL NOT NULL,
    close  REAL NOT NULL,
    volume REAL NOT NULL,
    PRIMARY KEY (symbol, date)
);
CREATE INDEX IF NOT EXISTS ix_bars_date ON bars(date);";
        command.ExecuteNonQuery();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _connection?.Dispose();
            _connection = null;
        }
    }
}
